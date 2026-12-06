using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Storyworthtelling.Pipeline;

namespace Storyworthtelling.Remarkable;

public class RemarkableStorageClient : IRemarkableClient
{
    private const string FilesUrl = "https://internal.cloud.remarkable.com/doc/v2/files";

    private readonly HttpClient httpClient;
    private readonly IRemarkableAuthProvider authProvider;

    public RemarkableStorageClient(HttpClient httpClient, IRemarkableAuthProvider authProvider)
    {
        this.httpClient = httpClient;
        this.authProvider = authProvider;
    }

    public Task Upload(string title, byte[] pdfBytes, string? parentFolderId, CancellationToken cancellationToken) =>
        Upload(title, new MemoryStream(pdfBytes, writable: false), pdfBytes.LongLength, parentFolderId, cancellationToken);

    // Streamed with its length stated (efficiency audit §18): the request reads the file as it goes rather than
    // holding it, and a stated length keeps the stack from buffering it to find one.
    public async Task Upload(string title, Stream pdf, long length, string? parentFolderId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (RemarkableLimits.TooLarge(length) is { } tooLarge)
            throw tooLarge;

        // The document metadata: file_name always, and parent only when delivering into a folder — an
        // empty/absent parent means the account root, so the root path is byte-identical to before.
        var meta = string.IsNullOrEmpty(parentFolderId)
            ? Base64Meta(new { file_name = title })
            : Base64Meta(new { file_name = title, parent = parentFolderId });

        try
        {
            using var request = await CreateRequest(HttpMethod.Post, FilesUrl, cancellationToken);
            request.Headers.Add("rm-meta", meta);
            request.Headers.Add("rm-source", "RoR-Browser");
            request.Content = new StreamContent(pdf);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
            request.Content.Headers.ContentLength = length;

            using var response = await httpClient.SendAsync(request, cancellationToken);
            await EnsureSuccess(response, "upload", title);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && MemoryFailure.IsOutOfMemory(ex))
        {
            throw new RemarkableRefusedException(RemarkableRefusal.OutOfMemory, length, ex);
        }
    }

    public async Task<string> EnsureFolder(string name, CancellationToken cancellationToken)
    {
        // Reuse an existing folder of this name (so delivery doesn't spawn duplicate folders); otherwise
        // create one. The collection wire format is reconstructed from the docs — a metadata-only POST with
        // type=collection and no PDF body — and the first live run verifies the cloud accepts it.
        var existing = await FindCollectionId(name, cancellationToken);
        if (existing is not null)
            return existing;

        var meta = Base64Meta(new { file_name = name, type = "collection" });
        using var request = await CreateRequest(HttpMethod.Post, FilesUrl, cancellationToken);
        request.Headers.Add("rm-meta", meta);
        request.Headers.Add("rm-source", "RoR-Browser");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccess(response, "folder create", name);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return ReadCreatedId(body)
            ?? throw new HttpRequestException($"reMarkable folder create for '{name}' returned no id.");
    }

    public async Task<IReadOnlyList<RemarkableDoc>> ListRecent()
    {
        // NOTE: the v2 read path is not exercised by the upload flow and needs verification against the
        // live reMarkable cloud. The metadata listing is parsed tolerantly so a schema difference surfaces
        // as an empty/partial list rather than a crash.
        using var request = await CreateRequest(HttpMethod.Get, FilesUrl);
        var response = await httpClient.SendAsync(request);
        await EnsureSuccess(response, "list");

        var json = await response.Content.ReadAsStringAsync();
        return ParseEntries(json).Select(e => new RemarkableDoc { Id = e.Id, Title = e.Title, PdfBytes = [] }).ToList();
    }

    public async Task<RemarkableDoc?> DownloadByTitle(string title)
    {
        var match = (await ListRecent()).FirstOrDefault(d =>
            string.Equals(d.Title, title, StringComparison.OrdinalIgnoreCase));
        if (match is null)
            return null;

        using var request = await CreateRequest(HttpMethod.Get, $"{FilesUrl}/{match.Id}");
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/pdf"));
        var response = await httpClient.SendAsync(request);
        await EnsureSuccess(response, "download", title);

        var bytes = await response.Content.ReadAsByteArrayAsync();
        return new RemarkableDoc { Id = match.Id, Title = match.Title, PdfBytes = bytes };
    }

    public async Task MoveToTrash(string docId)
    {
        using var request = await CreateRequest(HttpMethod.Delete, $"{FilesUrl}/{docId}");
        var response = await httpClient.SendAsync(request);
        await EnsureSuccess(response, "trash", docId);
    }

    // What the next log needs to tell a wrong route from a wrong method: the request's method, its route with a
    // document id left out, and — a 405 says so — the methods the route does take (the Allow header).
    private static string CallShape(HttpResponseMessage response)
    {
        var request = response.RequestMessage;
        if (request?.RequestUri is null)
            return string.Empty;

        var path = request.RequestUri.AbsolutePath;
        const string files = "/doc/v2/files";
        if (path.StartsWith(files + "/", StringComparison.Ordinal))
            path = files + "/{id}";

        var allowed = response.Content.Headers.Allow.Count > 0
            ? $"; allows {string.Join(", ", response.Content.Headers.Allow)}"
            : string.Empty;
        return $" [{request.Method} {path}{allowed}]";
    }

    // Throws on a non-success response, INCLUDING the response body in the message. reMarkable returns a
    // short explanation in the body (e.g. why a 405/400 was refused); dropping it left every failure a bare
    // status code with no way to tell a stale endpoint from a rejected payload from a bad token — which is
    // exactly what made the Canonizer delivery gap (D-04) impossible to diagnose from the device.
    private static async Task EnsureSuccess(HttpResponseMessage response, string action, string? subject = null)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = string.Empty;
        try
        {
            body = (await response.Content.ReadAsStringAsync()).Trim();
        }
        catch
        {
            // The body is best-effort diagnostics; never let reading it mask the real status.
        }

        const int maxBody = 500;
        var snippet = body.Length > maxBody ? string.Concat(body.AsSpan(0, maxBody), "…") : body;
        var forClause = string.IsNullOrEmpty(subject) ? string.Empty : $" for '{subject}'";
        var detail = snippet.Length > 0 ? $" — {snippet}" : string.Empty;
        throw new HttpRequestException(
            $"reMarkable {action} failed: {(int)response.StatusCode} ({response.StatusCode}){forClause}{CallShape(response)}{detail}",
            inner: null,
            response.StatusCode);
    }

    private static string Base64Meta(object metadata) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(metadata)));

    private async Task<HttpRequestMessage> CreateRequest(
        HttpMethod method, string url, CancellationToken cancellationToken = default)
    {
        var userToken = await authProvider.GetUserToken(cancellationToken);
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
        return request;
    }

    // The id of an existing folder (collection) with this name, or null if none exists.
    private async Task<string?> FindCollectionId(string name, CancellationToken cancellationToken)
    {
        using var request = await CreateRequest(HttpMethod.Get, FilesUrl, cancellationToken);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccess(response, "list");

        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return ParseEntries(json)
            .FirstOrDefault(e => e.IsCollection && string.Equals(e.Title, name, StringComparison.OrdinalIgnoreCase))
            ?.Id;
    }

    private sealed record Entry(string Id, string Title, bool IsCollection);

    // Tolerant parse: accepts either a bare array or an object wrapping an array, reads id/title from the
    // common reMarkable field names, and flags collections (folders) by their type field.
    private static List<Entry> ParseEntries(string json)
    {
        var entries = new List<Entry>();
        if (string.IsNullOrWhiteSpace(json))
            return entries;

        using var parsed = JsonDocument.Parse(json);
        var root = parsed.RootElement;
        var array = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("entries", out var e) ? e
            : root.TryGetProperty("documents", out var d) ? d
            : default;

        if (array.ValueKind != JsonValueKind.Array)
            return entries;

        foreach (var item in array.EnumerateArray())
        {
            var id = ReadString(item, "id", "ID", "DocumentID");
            var title = ReadString(item, "file_name", "VissibleName", "visibleName", "name");
            var type = ReadString(item, "type", "Type");
            if (id is not null && title is not null)
                entries.Add(new Entry(id, title, IsCollectionType(type)));
        }

        return entries;
    }

    private static bool IsCollectionType(string? type) =>
        type is not null && type.Contains("collection", StringComparison.OrdinalIgnoreCase);

    private static string? ReadCreatedId(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        using var parsed = JsonDocument.Parse(json);
        return ReadString(parsed.RootElement, "id", "ID", "DocumentID");
    }

    private static string? ReadString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
            if (element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        return null;
    }
}
