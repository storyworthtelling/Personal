using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Remarkable.Ink;

namespace Storyworthtelling.Remarkable;

/// <summary>
/// List, read and trash through the cloud's sync protocol, for when the document route refuses them: a root hash and
/// generation, then content-addressed index and file blobs. It follows the maintained rmapi client call for call. A blob is
/// asked for by its hash <b>and</b> the name it was stored under (<c>rm-filename</c>): without the name the cloud answers 400,
/// which is what kept every read-back from working until Dec 2026. Every step says what it did and what the cloud answered
/// (<see cref="RemarkableReply"/>: a refusal's status, method, route without ids, headers and body, redacted) for the weekly
/// log loop to read.
///
/// <para>The cloud keeps a page and what was written on it apart, so a read draws the ink onto the PDF (<see cref="InkOnPdf"/>).
/// Ink that can't be read is refused (501): handing back the unmarked PDF would read as a blank page, and Constitution
/// records a blank page as a skip.</para>
/// </summary>
public sealed class RemarkableSyncClient(HttpClient http, IRemarkableAuthProvider authProvider, Action<bool, string>? trail = null, Func<DateTimeOffset>? clock = null)
{
    private const string Host = "https://internal.cloud.remarkable.com";
    // Read and written at different versions, as the maintained clients do.
    private const string RootReadUrl = Host + "/sync/v4/root";
    private const string RootWriteUrl = Host + "/sync/v3/root";
    private const string BlobUrl = Host + "/sync/v3/files/";
    private const string RootName = "root.docSchema";
    private const string DocumentSuffix = ".docSchema";
    private const int RootAttempts = 3;
    private const int ListConcurrency = 4;

    private readonly Func<DateTimeOffset> clock = clock ?? (() => DateTimeOffset.UtcNow);
    private readonly Dictionary<string, SyncDoc> known = [];
    private readonly object gate = new();

    private sealed record Root(string Hash, long Generation);

    public sealed record SyncDoc(string Id, string Title, string Parent, string Type, bool Deleted, string EntryHash, long LastModified = 0);

    /// <summary>Every document that is not a folder and not in the trash, the newest first. A document's metadata is fetched once for as long as its hash does not change.</summary>
    public async Task<IReadOnlyList<RemarkableDoc>> ListAsync(CancellationToken cancellation = default) =>
        (await ListDocsAsync(cancellation)).Docs.Select(doc => new RemarkableDoc { Id = doc.Id, Title = doc.Title, PdfBytes = [] }).ToList();

    // The live documents, and how many entries of the root could not be read (their titles are unknown).
    private async Task<(IReadOnlyList<SyncDoc> Docs, int Unread)> ListDocsAsync(CancellationToken cancellation)
    {
        var watch = Stopwatch.StartNew();
        var (_, rootIndex) = await ReadRootAsync(cancellation);
        var cached = 0;
        var fetched = 0;
        var failures = new List<Exception>();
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
                lock (gate)
                {
                    failures.Add(failure);
                }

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

        var failed = failures.Count;
        trail?.Invoke(failed > 0, $"REMARKABLE sync list: {(failed > 0 ? "partial" : "ok")} entries={rootIndex.Entries.Count} fetched={fetched} cached={cached} failed={failed} ms={watch.ElapsedMilliseconds}{Causes(failures)}");
        if (failed > 0 && failed == rootIndex.Entries.Count)
        {
            throw failures[0];
        }

        return (docs.Where(doc => doc.Type == "DocumentType" && !doc.Deleted && doc.Parent != "trash").OrderByDescending(doc => doc.LastModified).ToList(), failed);
    }

    // Why entries could not be read, counted by kind, the commonest first: this client's own words for a blob it couldn't use,
    // the status for a refusal, else the exception's types. Never a title, an id or a message that isn't ours.
    private static string Causes(IReadOnlyList<Exception> failures) =>
        failures.Count == 0
            ? string.Empty
            : " because " + string.Join(", ", failures.GroupBy(Cause, StringComparer.Ordinal)
                .OrderByDescending(group => group.Count()).ThenBy(group => group.Key, StringComparer.Ordinal)
                .Take(5).Select(group => $"{group.Count()}x {group.Key}"));

    private static string Cause(Exception failure) => failure switch
    {
        HttpRequestException { StatusCode: HttpStatusCode.BadGateway } own when own.Message.StartsWith(UnreadableWords, StringComparison.Ordinal) => own.Message[UnreadableWords.Length..].TrimEnd('.'),
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        _ => ExceptionShape.TypeChain(failure),
    };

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

            var docIndex = await ReadIndexAsync(entry.Hash, entry.Id + DocumentSuffix, "document index", cancellation);
            var metaEntry = docIndex.Entries.FirstOrDefault(item => item.Id.EndsWith(".metadata", StringComparison.Ordinal))
                ?? throw Unreadable("document index has no metadata file");

            var metadata = JsonNode.Parse(await GetTextAsync(metaEntry.Hash, metaEntry.Id, "metadata", cancellation)) as JsonObject
                ?? throw Unreadable("metadata is not an object");
            metadata["parent"] = "trash";
            metadata["metadatamodified"] = true;
            metadata["lastModified"] = clock().ToUnixTimeMilliseconds().ToString();
            var metaBytes = Encoding.UTF8.GetBytes(metadata.ToJsonString());
            var metaHash = Sha256(metaBytes);
            await PutBlobAsync(metaHash, metaEntry.Id, metaBytes, "put metadata", cancellation);

            var newDoc = docIndex.Replacing(metaEntry.Id, metaEntry with { Hash = metaHash, Size = metaBytes.Length });
            var docBytes = Encoding.UTF8.GetBytes(newDoc.DocumentText());
            var docHash = newDoc.DocumentHash();
            await PutBlobAsync(docHash, docId + DocumentSuffix, docBytes, "put document index", cancellation);

            var newRoot = rootIndex.Replacing(docId, entry with { Hash = docHash, Size = newDoc.Entries.Sum(item => item.Size) });
            var rootBytes = Encoding.UTF8.GetBytes(newRoot.RootText());
            var rootHash = newRoot.RootHash();
            await PutBlobAsync(rootHash, RootName, rootBytes, "put root index", cancellation);

            if (await PutRootAsync(rootHash, root.Generation, cancellation))
            {
                trail?.Invoke(false, $"REMARKABLE sync trash: ok attempts={attempt} ms={watch.ElapsedMilliseconds}");
                return;
            }

            trail?.Invoke(true, $"REMARKABLE sync trash: the root moved under it (attempt {attempt} of {RootAttempts})");
        }

        throw new HttpRequestException("reMarkable trash failed: the cloud's root kept changing.", null, HttpStatusCode.Conflict);
    }

    /// <summary>
    /// The document's PDF by its title with whatever was written on it drawn in, the newest when several share the title; null
    /// when there is none. One whose ink can't be read is refused (501), and so is a title that isn't among the documents a
    /// partial listing did read (502): it may be one of those it didn't.
    /// </summary>
    public async Task<RemarkableDoc?> DownloadByTitleAsync(string title, CancellationToken cancellation = default)
    {
        var (docs, unread) = await ListDocsAsync(cancellation);
        var doc = docs.FirstOrDefault(item => string.Equals(item.Title, title, StringComparison.OrdinalIgnoreCase));
        if (doc is null)
        {
            return unread == 0 ? null : throw Unreadable("the listing is incomplete, so the document may be one it couldn’t read");
        }

        var index = await ReadIndexAsync(doc.EntryHash, doc.Id + DocumentSuffix, "document index", cancellation);
        var ink = index.Entries.Where(item => item.Id.EndsWith(".rm", StringComparison.Ordinal)).ToList();
        if (Find(index, ".pdf") is not { } pdf)
        {
            trail?.Invoke(true, $"REMARKABLE sync read: no PDF among files={index.Entries.Count} inkPages={ink.Count}");
            throw new HttpRequestException("reMarkable read-back failed: it has no PDF to hand back.", null, HttpStatusCode.NotImplemented);
        }

        var bytes = await GetBytesAsync(pdf.Hash, pdf.Id, "pdf", cancellation);
        if (ink.Count == 0)
        {
            trail?.Invoke(false, $"REMARKABLE sync read: ok files={index.Entries.Count} inkPages=0");
            return new RemarkableDoc { Id = doc.Id, Title = doc.Title, PdfBytes = bytes };
        }

        try
        {
            var content = Find(index, ".content") ?? throw new InkUnreadableException("the document has no page list");
            var pages = await GetTextAsync(content.Hash, content.Id, "content", cancellation);
            var inkByPage = new Dictionary<string, byte[]>();
            foreach (var page in ink)
            {
                inkByPage[Path.GetFileNameWithoutExtension(page.Id)] = await GetBytesAsync(page.Hash, page.Id, "ink", cancellation);
            }

            var drawn = InkOnPdf.Draw(bytes, pages, inkByPage);
            trail?.Invoke(drawn.Unplaced > 0, $"REMARKABLE sync read: ok files={index.Entries.Count} inkPages={ink.Count} marks={drawn.Marks} unplaced={drawn.Unplaced}");
            return new RemarkableDoc { Id = doc.Id, Title = doc.Title, PdfBytes = drawn.Pdf, Written = drawn.Written };
        }
        catch (InkUnreadableException unreadable)
        {
            trail?.Invoke(true, $"REMARKABLE sync read: ink not readable, {unreadable.Message} ({ExceptionShape.TypeChain(unreadable)}) inkPages={ink.Count} inkBytes={ink.Sum(item => item.Size)}");
            throw new HttpRequestException($"reMarkable read-back failed: {unreadable.Message}.", unreadable, HttpStatusCode.NotImplemented);
        }
    }

    private static IndexEntry? Find(BlobIndex index, string suffix) =>
        index.Entries.FirstOrDefault(item => item.Id.EndsWith(suffix, StringComparison.Ordinal));

    private async Task<SyncDoc> ReadMetadataAsync(IndexEntry entry, CancellationToken cancellation)
    {
        var index = await ReadIndexAsync(entry.Hash, entry.Id + DocumentSuffix, "document index", cancellation);
        var meta = index.Entries.FirstOrDefault(item => item.Id.EndsWith(".metadata", StringComparison.Ordinal))
            ?? throw Unreadable("document index has no metadata file");
        using var json = JsonDocument.Parse(await GetTextAsync(meta.Hash, meta.Id, "metadata", cancellation));
        var root = json.RootElement;
        return new SyncDoc(
            entry.Id,
            Text(root, "visibleName"),
            Text(root, "parent"),
            Text(root, "type"),
            root.TryGetProperty("deleted", out var deleted) && deleted.ValueKind == JsonValueKind.True,
            entry.Hash,
            long.TryParse(Text(root, "lastModified"), out var modified) ? modified : 0);
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private async Task<(Root Root, BlobIndex Index)> ReadRootAsync(CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Get, RootReadUrl, cancellation);
        var body = await SendAsync(request, "root", cancellation);
        using var json = JsonDocument.Parse(Encoding.UTF8.GetString(body));
        var hash = Text(json.RootElement, "hash");
        var generation = json.RootElement.TryGetProperty("generation", out var value) && value.TryGetInt64(out var number) ? number : 0;
        var index = await ReadIndexAsync(hash, RootName, "root index", cancellation);
        trail?.Invoke(false, $"REMARKABLE sync root: schema={index.Schema} entries={index.Entries.Count}");
        return (new Root(hash, generation), index);
    }

    private async Task<BlobIndex> ReadIndexAsync(string hash, string fileName, string step, CancellationToken cancellation)
    {
        var text = await GetTextAsync(hash, fileName, step, cancellation);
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

    private async Task<string> GetTextAsync(string hash, string fileName, string step, CancellationToken cancellation) =>
        Encoding.UTF8.GetString(await GetBytesAsync(hash, fileName, step, cancellation));

    private async Task<byte[]> GetBytesAsync(string hash, string fileName, string step, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Get, BlobUrl + hash, cancellation);
        request.Headers.Add("rm-filename", fileName);
        return await SendAsync(request, "get " + step, cancellation);
    }

    private async Task PutBlobAsync(string hash, string fileName, byte[] bytes, string step, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Put, BlobUrl + hash, cancellation);
        request.Headers.Add("rm-filename", fileName);
        request.Headers.Add("x-goog-hash", "crc32c=" + Crc32C.Base64(bytes));
        request.Content = new ByteArrayContent(bytes);
        request.Content.Headers.ContentType = fileName == RootName
            ? new MediaTypeHeaderValue("text/plain", "UTF-8")
            : new MediaTypeHeaderValue("application/octet-stream");
        await SendAsync(request, step, cancellation);
    }

    // True when the cloud took the new root; false when its generation had moved (412 or 409), so the chain is built again from the new root.
    private async Task<bool> PutRootAsync(string hash, long generation, CancellationToken cancellation)
    {
        using var request = await CreateRequest(HttpMethod.Put, RootWriteUrl, cancellation);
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
        response.RequestMessage ??= request;
        await RemarkableStorageClient.EnsureSuccess(response, "sync", step, trail, cancellation);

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

    // What follows these words is always this client's own, so it may be logged.
    private const string UnreadableWords = "reMarkable sync failed: ";

    private static HttpRequestException Unreadable(string what) => new($"{UnreadableWords}{what}.", null, HttpStatusCode.BadGateway);
}
