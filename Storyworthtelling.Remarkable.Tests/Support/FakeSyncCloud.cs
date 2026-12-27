using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Storyworthtelling.Remarkable.Tests.Support;

// A stand-in for the sync cloud, as strict as the live one has been seen to be: a blob is only handed over under the
// rm-filename it was stored with (400 otherwise, a missing header included), and a new root is only taken as schema 4, its
// entries sorted by id, named by the SHA-256 of its own text. The document route refuses list, read and delete with 405.
// The indexes are written out here by hand rather than through BlobIndex, so the two cannot be wrong together.
public sealed class FakeSyncCloud : HttpMessageHandler
{
    public Dictionary<string, byte[]> Blobs { get; } = [];
    public Dictionary<string, HashSet<string>> Names { get; } = [];
    public List<(string Method, string Path, string? FileName)> Calls { get; } = [];
    public string RootHash { get; private set; } = string.Empty;
    public long Generation { get; private set; } = 7;
    public int RootConflicts { get; set; }
    public HttpStatusCode? SyncRootStatus { get; set; }
    public int Schema { get; set; } = 3;
    private readonly List<(string Hash, string Id, int Files, long Size)> docs = [];

    public static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public void AddDocument(
        string id, string title, string parent = "", string type = "DocumentType", byte[]? pdf = null,
        string? content = null, IReadOnlyDictionary<string, byte[]>? ink = null, string lastModified = "1",
        bool withMetadata = true, string? metadata = null)
    {
        var files = new List<(string Hash, string Name, long Size)>();
        void Add(byte[] bytes, string name) => files.Add((Put(Sha(bytes), bytes, name), name, bytes.Length));

        if (withMetadata)
        {
            Add(Encoding.UTF8.GetBytes(metadata ?? JsonSerializer.Serialize(new { visibleName = title, parent, type, deleted = false, lastModified, version = 3 })), id + ".metadata");
        }

        Add(pdf ?? Encoding.UTF8.GetBytes("%PDF-fake " + title), id + ".pdf");
        if (content is not null)
        {
            Add(Encoding.UTF8.GetBytes(content), id + ".content");
        }

        foreach (var (page, bytes) in ink ?? new Dictionary<string, byte[]>())
        {
            Add(bytes, $"{id}/{page}.rm");
        }

        files = files.OrderBy(file => file.Name, StringComparer.Ordinal).ToList();
        var size = files.Sum(file => file.Size);
        // A document's index: schema 4 names its owner in the header line.
        var text = (Schema == 4 ? $"4\n0:{id}:{files.Count}:{size}\n" : "3\n") + string.Concat(files.Select(file => $"{file.Hash}:0:{file.Name}:0:{file.Size}\n"));
        var hash = Sha(files.SelectMany(file => Convert.FromHexString(file.Hash)).ToArray());
        Put(hash, Encoding.UTF8.GetBytes(text), id + ".docSchema");
        docs.Add((hash, id, files.Count, size));

        var sorted = docs.OrderBy(doc => doc.Id, StringComparer.Ordinal).ToList();
        var kind = Schema == 4 ? "0" : "80000000";
        var root = Encoding.UTF8.GetBytes((Schema == 4 ? $"4\n0:.:{docs.Count}:{docs.Sum(doc => doc.Size)}\n" : "3\n")
            + string.Concat(sorted.Select(doc => $"{doc.Hash}:{kind}:{doc.Id}:{doc.Files}:{doc.Size}\n")));
        RootHash = Put(Sha(root), root, "root.docSchema");
    }

    private string Put(string hash, byte[] bytes, string name)
    {
        Blobs[hash] = bytes;
        // The same bytes stored under two names are one blob, asked for by either.
        (Names.TryGetValue(hash, out var names) ? names : Names[hash] = []).Add(name);
        return hash;
    }

    public string RootText => Encoding.UTF8.GetString(Blobs[RootHash]);

    private static bool IsAValidNewRoot(string hash, byte[] bytes)
    {
        var lines = Encoding.UTF8.GetString(bytes).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var entries = lines.Skip(2).Select(line => line.Split(':')).ToList();
        return lines[0] == "4" && lines[1] == $"0:.:{entries.Count}:{entries.Sum(entry => long.Parse(entry[4]))}"
            && entries.All(entry => entry[1] == "0")
            && entries.Select(entry => entry[2]).SequenceEqual(entries.Select(entry => entry[2]).Order(StringComparer.Ordinal))
            && hash == Sha(bytes);
    }

    public string MetadataOf(string id)
    {
        var root = BlobIndex.TryParse(Encoding.UTF8.GetString(Blobs[RootHash]))!;
        var doc = BlobIndex.TryParse(Encoding.UTF8.GetString(Blobs[root.Entries.Single(entry => entry.Id == id).Hash]))!;
        return Encoding.UTF8.GetString(Blobs[doc.Entries.Single(entry => entry.Id.EndsWith(".metadata")).Hash]);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        Calls.Add((request.Method.Method, path, request.Headers.TryGetValues("rm-filename", out var name) ? name.Single() : null));
        HttpResponseMessage Reply(HttpStatusCode status, string body = "", params string[] allow)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(body), RequestMessage = request };
            foreach (var method in allow)
            {
                response.Content.Headers.Allow.Add(method);
            }

            return response;
        }

        if (path.StartsWith("/doc/v2/files"))
        {
            return request.Method == HttpMethod.Post ? Reply(HttpStatusCode.OK, "{}") : Reply(HttpStatusCode.MethodNotAllowed, "no", "POST", "OPTIONS");
        }

        if (path == "/sync/v4/root" && request.Method == HttpMethod.Get)
        {
            return SyncRootStatus is { } status ? Reply(status, "{\"error\":\"nope\"}")
                : Reply(HttpStatusCode.OK, JsonSerializer.Serialize(new { hash = RootHash, generation = Generation, schemaVersion = Schema }));
        }

        if (path == "/sync/v3/root" && request.Method == HttpMethod.Put)
        {
            if (RootConflicts > 0)
            {
                RootConflicts--;
                Generation++;
                return Reply(HttpStatusCode.PreconditionFailed, "{\"error\":\"generation\"}");
            }

            var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement;
            if (body.GetProperty("generation").GetInt64() != Generation)
            {
                return Reply(HttpStatusCode.PreconditionFailed);
            }

            var newRoot = body.GetProperty("hash").GetString()!;
            if (!IsAValidNewRoot(newRoot, Blobs[newRoot]))
            {
                return Reply(HttpStatusCode.BadRequest, "{\"message\":\"invalid root schema\"}");
            }

            RootHash = newRoot;
            Generation++;
            return Reply(HttpStatusCode.OK, JsonSerializer.Serialize(new { generation = Generation }));
        }

        var hash = path[(path.LastIndexOf('/') + 1)..];
        if (request.Method == HttpMethod.Get)
        {
            if (Names.TryGetValue(hash, out var stored) && !stored.Contains(Calls[^1].FileName ?? string.Empty))
            {
                return Reply(HttpStatusCode.BadRequest, "{\"message\":\"unexpected 'rm-filename' http header\"}");
            }

            return Blobs.TryGetValue(hash, out var bytes) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes), RequestMessage = request } : Reply(HttpStatusCode.NotFound);
        }

        var data = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        if (Calls[^1].FileName is not { } given)
        {
            return Reply(HttpStatusCode.BadRequest, "{\"message\":\"unexpected 'rm-filename' http header\"}");
        }

        Put(hash, data, given);
        return Reply(HttpStatusCode.OK);
    }
}
