using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Storyworthtelling.Diagnostics;

namespace Storyworthtelling.Remarkable;

/// <summary>
/// List, read and trash through the cloud's sync protocol, for when the document route refuses them. BEST ATTEMPT: written
/// from the published protocol (a root hash and generation, content-addressed index and metadata blobs) and never run against
/// the live cloud, so every step says what it did and what the cloud answered (<see cref="RemarkableTrail"/>: status, method,
/// route without ids, allowed methods, the reply's shape, never a value) for the weekly log loop to read.
///
/// <para>Reading a page back does <b>not</b> flatten pen strokes: a page with strokes is refused (501), because handing back the
/// unmarked PDF would read as a blank page, and Constitution records a blank page as a skip.</para>
/// </summary>
public sealed class RemarkableSyncClient(HttpClient http, IRemarkableAuthProvider authProvider, Action<bool, string>? trail = null, Func<DateTimeOffset>? clock = null)
{
    private const string Host = "https://internal.cloud.remarkable.com";
    private const string RootUrl = Host + "/sync/v3/root";
    private const string BlobUrl = Host + "/sync/v3/files/";
    private const int RootAttempts = 3;
    private const int ListConcurrency = 4;

    private readonly Func<DateTimeOffset> clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Dictionary<string, SyncDoc> known = [];
    private readonly object gate = new();

    private sealed record Root(string Hash, long Generation);

    public sealed record SyncDoc(string Id, string Title, string Parent, string Type, bool Deleted, string EntryHash);

    /// <summary>Every document that is not a folder and not in the trash. A document's metadata is fetched once for as long as its hash does not change.</summary>
    public async Task<IReadOnlyList<RemarkableDoc>> ListAsync(CancellationToken cancellation = default) =>
        (await ListDocsAsync(cancellation)).Select(doc => new RemarkableDoc { Id = doc.Id, Title = doc.Title, PdfBytes = [] }).ToList();

    private async Task<IReadOnlyList<SyncDoc>> ListDocsAsync(CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        var (_, rootIndex) = await ReadRootAsync(cancellation);
        var cached = 0;
        var fetched = 0;
        var failed = 0;
        Exception? firstFailure = null;
        var docs = new List<SyncDoc>();
        using var limit = new SemaphoreSlim(ListConcurrency);

        var work = rootIndex.Entries.Select(async entry =>
        {
            SyncDoc? doc;
            lock (gate)
            {
                known.TryGetValue(entry.Hash, out doc);
            }

            if (doc is not null)
            {
                Interlocked.Increment(ref cached);
                return doc;
            }

            await limit.WaitAsync(cancellation);
            try
            {
                doc = await ReadMetadataAsync(entry, cancellation);
                lock (gate)
                {
                    known[entry.Hash] = doc;
                }

                Interlocked.Increment(ref fetched);
                return doc;
            }
            catch (Exception failure) when (failure is HttpRequestException or JsonException or InvalidOperationException)
            {
                Interlocked.Increment(ref failed);
                firstFailure ??= failure;
                return null;
            }
            finally
            {
                limit.Release();
            }
        }).ToList();

        foreach (var doc in await Task.WhenAll(work))
        {
            if (doc is not null)
            {
                docs.Add(doc);
            }
        }

        trail?.Invoke(failed > 0, $"REMARKABLE sync list: {(failed > 0 ? "partial" : "ok")} entries={rootIndex.Entries.Count} fetched={fetched} cached={cached} failed={failed} ms={watch.ElapsedMilliseconds}");
        if (failed > 0 && failed == rootIndex.Entries.Count && firstFailure is not null)
        {
            throw firstFailure;
        }

        return docs.Where(doc => doc.Type == "DocumentType" && !doc.Deleted && doc.Parent != "trash").ToList();
    }

    /// <summary>Moves a document to the trash: its metadata gets the trash as its parent, and the new blobs and the root are written up the chain.</summary>
    public async Task TrashAsync(string docId, CancellationToken cancellation = default)
    {
        var watch = Stopwatch.StartNew();
        for (var attempt = 1; attempt <= RootAttempts; attempt++)
        {
            var (root, rootIndex) = await ReadRootAsync(cancellation);
            var entry = rootIndex.Entries.FirstOrDefault(item => item.Id == docId);
            if (entry is null)
            {
                trail?.Invoke(true, "REMARKABLE sync trash: the document is not in the root index");
                throw new HttpRequestException("reMarkable trash failed: the document is not in the cloud's root index.", null, HttpStatusCode.NotFound);
            }

            var docIndex = await ReadIndexAsync(entry.Hash, "document index", cancellation);
            var metaEntry = docIndex.Entries.FirstOrDefault(item => item.Id.EndsWith(".metadata", StringComparison.Ordinal))
                ?? throw Unreadable("document index has no metadata file");

            var metadata = JsonNode.Parse(await GetTextAsync(metaEntry.Hash, "metadata", cancellation)) as JsonObject
                ?? throw Unreadable("metadata is not an object");
            metadata["parent"] = "trash";
            metadata["metadatamodified"] = true;
            metadata["lastModified"] = clock().ToUnixTimeMilliseconds().ToString();
            var metaBytes = Encoding.UTF8.GetBytes(metadata.ToJsonString());
            var metaHash = Sha256(metaBytes);
            await PutBlobAsync(metaHash, docId + ".metadata", metaBytes, "put metadata", cancellation);

            var newDoc = docIndex.Replacing(metaEntry.Id, metaEntry with { Hash = metaHash, Size = metaBytes.Length });
            var docBytes = Encoding.UTF8.GetBytes(newDoc.Serialize());
            var docHash = newDoc.Hash();
            await PutBlobAsync(docHash, docId + ".docSchema", docBytes, "put document index", cancellation);

            var newRoot = rootIndex.Replacing(docId, entry with { Hash = docHash, Size = newDoc.Entries.Sum(item => item.Size) });
            var rootBytes = Encoding.UTF8.GetBytes(newRoot.Serialize());
            var rootHash = newRoot.Hash();
            await PutBlobAsync(rootHash, "root.docSchema", rootBytes, "put root index", cancellation);

            if (await PutRootAsync(rootHash, root.Generation, cancellation))
            {
                trail?.Invoke(false, $"REMARKABLE sync trash: ok attempts={attempt} ms={watch.ElapsedMilliseconds}");
                return;
            }

            trail?.Invoke(true, $"REMARKABLE sync trash: the root moved under it (attempt {attempt} of {RootAttempts})");
        }

        throw new HttpRequestException("reMarkable trash failed: the cloud's root kept changing.", null, HttpStatusCode.Conflict);
    }

    /// <summary>The page's PDF by the document's title; null when no such document. A page with pen strokes is refused (501): they are not flattened here.</summary>
    public async Task<RemarkableDoc?> DownloadByTitleAsync(string title, CancellationToken cancellation = default)
    {
        var doc = (await ListDocsAsync(cancellation)).FirstOrDefault(item => string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase));
        if (doc is null)
        {
            return null;
        }

        var index = await ReadIndexAsync(doc.EntryHash, "document index", cancellation);
        var strokes = index.Entries.Where(item => item.Id.EndsWith(".rm", StringComparison.Ordinal)).ToList();
        var pdf = index.Entries.FirstOrDefault(item => item.Id.EndsWith(".pdf", StringComparison.Ordinal));
        trail?.Invoke(strokes.Count > 0 || pdf is null, $"REMARKABLE sync read: files={index.Entries.Count} pdf={(pdf is null ? 0 : 1)} strokePages={strokes.Count} strokeBytes={strokes.Sum(item => item.Size)}");
        if (strokes.Count > 0 || pdf is null)
        {
            var why = pdf is null ? "it has no PDF to hand back" : "its pen strokes cannot be flattened into the PDF yet";
            throw new HttpRequestException($"reMarkable read-back failed: {why}.", null, HttpStatusCode.NotImplemented);
        }

        var bytes = await GetBytesAsync(pdf.Hash, "pdf", cancellation);
        return new RemarkableDoc { Id = doc.Id, Title = doc.Title, PdfBytes = bytes };
    }

    private async Task<SyncDoc> ReadMetadataAsync(IndexEntry entry, CancellationToken cancellation)
    {
        var index = await ReadIndexAsync(entry.Hash, "document index", cancellation);
        var meta = index.Entries.FirstOrDefault(item => item.Id.EndsWith(".metadata", StringComparison.Ordinal))
            ?? throw Unreadable("document index has no metadata file");
        using var json = JsonDocument.Parse(await GetTextAsync(meta.Hash, "metadata", cancellation));
        var root = json.RootElement;
        return new SyncDoc(
            entry.Id,
            Text(root, "visibleName"),
            Text(root, "parent"),
            Text(root, "type"),
            root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True,
            entry.Hash);
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private async Task<(Root Root, BlobIndex Index)> ReadRootAsync(CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Get, RootUrl, cancellation);
        var body = await SendAsync(request, "root", cancellation);
        using var json = JsonDocument.Parse(Encoding.UTF8.GetString(body));
        var hash = Text(json.RootElement, "hash");
        var generation = json.RootElement.TryGetProperty("generation", out var value) && value.TryGetInt64(out var number) ? number : 0;
        var index = await ReadIndexAsync(hash, "root index", cancellation);
        trail?.Invoke(false, $"REMARKABLE sync root: schema={index.Schema} entries={index.Entries.Count}");
        return (new Root(hash, generation), index);
    }

    private async Task<BlobIndex> ReadIndexAsync(string hash, string step, CancellationToken cancellation)
    {
        var text = await GetTextAsync(hash, step, cancellation);
        var index = BlobIndex.TryParse(text);
        if (index is null)
        {
            trail?.Invoke(true, $"REMARKABLE sync {step}: unreadable index, {RemarkableTrail.BodyShape(text)}, first line {FirstLine(text)}");
            throw Unreadable(step + " is not an index this reads");
        }

        return index;
    }

    // Only a short run of digits, which is an index's schema number, is ever quoted from a reply.
    private static string FirstLine(string text)
    {
        var line = text.Split('\n', 2)[0].Trim();
        return line.Length is > 0 and <= 3 && line.All(char.IsAsciiDigit) ? line : "(not a schema number)";
    }

    private async Task<string> GetTextAsync(string hash, string step, CancellationToken cancellation) =>
        Encoding.UTF8.GetString(await GetBytesAsync(hash, step, cancellation));

    private async Task<byte[]> GetBytesAsync(string hash, string step, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Get, BlobUrl + hash, cancellation);
        return await SendAsync(request, "get " + step, cancellation);
    }

    private async Task PutBlobAsync(string hash, string fileName, byte[] bytes, string step, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Put, BlobUrl + hash, cancellation);
        request.Headers.Add("rm-filename", fileName);
        request.Headers.Add("x-goog-hash", "crc32c=" + Crc32C.Base64(bytes));
        request.Content = new ByteArrayContent(bytes);
        await SendAsync(request, step, cancellation);
    }

    // True when the cloud took the new root; false when its generation had moved (412 or 409), so the chain is built again from the new root.
    private async Task<bool> PutRootAsync(string hash, long generation, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Put, RootUrl, cancellation);
        request.Headers.Add("rm-filename", "roothash");
        request.Content = new StringContent(JsonSerializer.Serialize(new { hash, generation, broadcast = true }), Encoding.UTF8, "application/json");
        try
        {
            await SendAsync(request, "put root", cancellation);
            return true;
        }
        catch (HttpRequestException refused) when (refused.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
        {
            return false;
        }
    }

    private async Task<byte[]> SendAsync(HttpRequestMessage request, string step, CancellationToken cancellation)
    {
        using var response = await http.SendAsync(request, cancellation);
        if (!response.IsSuccessStatusCode)
        {
            string? body = null;
            try
            {
                body = await response.Content.ReadAsStringAsync(cancellation);
            }
            catch (HttpRequestException)
            {
                // The shape of a reply that cannot be read is simply "empty".
            }

            var allow = response.Content.Headers.Allow.Count > 0 ? string.Join(", ", response.Content.Headers.Allow) : null;
            trail?.Invoke(true, RemarkableTrail.Failure("sync", step, (int)response.StatusCode, request.Method.Method, request.RequestUri!.AbsolutePath, allow, body));
            response.RequestMessage ??= request;
            await RemarkableStorageClient.EnsureSuccess(response, step);
        }

        return await response.Content.ReadAsByteArrayAsync(cancellation);
    }

    private async Task<HttpRequestMessage> CreateRequest(HttpMethod method, string url, CancellationToken cancellation)
    {
        var token = await authProvider.GetUserToken(cancellation);
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static HttpRequestException Unreadable(string what) => new($"reMarkable sync failed: {what}.", null, HttpStatusCode.BadGateway);
}
