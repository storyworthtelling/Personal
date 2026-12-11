using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Storyworthtelling.Remarkable.Tests.Support;

// A stand-in for the sync cloud: content-addressed blobs, a root hash with a generation, and the document route refusing
// list/read/delete with 405. Documents are added with their metadata, their PDF and any stroke pages.
public sealed class FakeSyncCloud : HttpMessageHandler
{
    public Dictionary<string, byte[]> Blobs { get; } = [];
    public List<(string Method, string Path, string? FileName)> Calls { get; } = [];
    public string RootHash { get; private set; } = string.Empty;
    public long Generation { get; private set; } = 7;
    public int RootConflicts { get; set; }
    public HttpStatusCode? SyncRootStatus { get; set; }
    public int Schema { get; set; } = 3;
    private readonly List<IndexEntry> docs = [];

    public static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public string AddDocument(string id, string title, string parent = "", string type = "DocumentType", bool withPdf = true, int strokePages = 0)
    {
        var files = new List<IndexEntry>();
        var meta = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { visibleName = title, parent, type, deleted = false, lastModified = "1" }));
        files.Add(Put(meta, id + ".metadata"));
        if (withPdf)
        {
            files.Add(Put(Encoding.UTF8.GetBytes("%PDF-fake " + title), id + ".pdf"));
        }

        for (var page = 0; page < strokePages; page++)
        {
            files.Add(Put([1, 2, 3, (byte)page], $"{id}/page{page}.rm"));
        }

        var index = new BlobIndex(Schema, files);
        Blobs[index.Hash()] = Encoding.UTF8.GetBytes(index.Serialize());
        docs.Add(new IndexEntry(index.Hash(), "80000000", id, files.Count, files.Sum(file => file.Size)));
        Publish();
        return index.Hash();
    }

    private IndexEntry Put(byte[] bytes, string name)
    {
        var hash = Sha(bytes);
        Blobs[hash] = bytes;
        return new IndexEntry(hash, "0", name, 0, bytes.Length);
    }

    private void Publish()
    {
        var root = new BlobIndex(Schema, docs);
        Blobs[root.Hash()] = Encoding.UTF8.GetBytes(root.Serialize());
        RootHash = root.Hash();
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

        if (path == "/sync/v3/root" && request.Method == HttpMethod.Get)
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

            RootHash = body.GetProperty("hash").GetString()!;
            Generation++;
            return Reply(HttpStatusCode.OK, JsonSerializer.Serialize(new { generation = Generation }));
        }

        var hash = path[(path.LastIndexOf('/') + 1)..];
        if (request.Method == HttpMethod.Get)
        {
            return Blobs.TryGetValue(hash, out var bytes) ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes), RequestMessage = request } : Reply(HttpStatusCode.NotFound);
        }

        var data = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        Blobs[hash] = data;
        return Reply(HttpStatusCode.OK);
    }
}
