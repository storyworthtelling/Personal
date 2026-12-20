using System.Net;
using System.Text;
using Storyworthtelling.Remarkable.Tests.Support;

namespace Storyworthtelling.Remarkable.Tests;

public class RemarkableSyncTests
{
    private static (RemarkableSyncClient Sync, FakeSyncCloud Cloud, List<(bool Problem, string Line)> Lines) Make()
    {
        var cloud = new FakeSyncCloud();
        var lines = new List<(bool, string)>();
        var sync = new RemarkableSyncClient(new HttpClient(cloud), new StubAuthProvider(), (problem, line) => lines.Add((problem, line)), () => DateTimeOffset.FromUnixTimeMilliseconds(1_700_000_000_000));
        return (sync, cloud, lines);
    }

    [Fact]
    public void AnIndexRoundTripsAndIsNamedByItsSortedHashes()
    {
        var a = new IndexEntry(new string('a', 64), "0", "b.metadata", 0, 5);
        var b = new IndexEntry(new string('b', 64), "0", "a.pdf", 0, 9);
        var index = new BlobIndex(3, [a, b]);

        Assert.Equal(["a.pdf", "b.metadata"], index.Entries.Select(entry => entry.Id));
        Assert.Equal(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Convert.FromHexString(b.Hash).Concat(Convert.FromHexString(a.Hash)).ToArray())).ToLowerInvariant(), index.Hash());
        Assert.Equal(index.Serialize(), BlobIndex.TryParse(index.Serialize())!.Serialize());
    }

    [Fact]
    public void ASchemaFourIndexKeepsItsHeaderLine()
    {
        var index = new BlobIndex(4, [new IndexEntry(new string('c', 64), "80000000", "doc", 3, 30)]);

        Assert.StartsWith("4\n0:.:1:30\n", index.Serialize());
        Assert.NotNull(BlobIndex.TryParse(index.Serialize()));
        Assert.Null(BlobIndex.TryParse("9\n"));
        Assert.Null(BlobIndex.TryParse("3\nnot:an:index\n"));
    }

    [Fact]
    public void Crc32CMatchesTheStandardCheckValue() =>
        Assert.Equal(Convert.ToBase64String([0xE3, 0x06, 0x92, 0x83]), Crc32C.Base64(Encoding.ASCII.GetBytes("123456789")));

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task ListingReturnsLiveDocumentsOnly(int schema)
    {
        var (sync, cloud, lines) = Make();
        cloud.Schema = schema;
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.AddDocument("doc-2", "Old page", parent: "trash");
        cloud.AddDocument("folder-1", "Folder", type: "CollectionType");

        var docs = await sync.ListAsync();

        Assert.Equal(["Workout Mon"], docs.Select(doc => doc.Title));
        Assert.Contains(lines, line => line.Line.StartsWith("REMARKABLE sync list: ok entries=3 fetched=3 cached=0"));
    }

    [Fact]
    public async Task ASecondListingFetchesNoMetadataAgain()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");
        await sync.ListAsync();
        var before = cloud.Calls.Count;

        await sync.ListAsync();

        Assert.Equal(2, cloud.Calls.Count - before); // the root and its index only
        Assert.Contains(lines, line => line.Line.Contains("fetched=0 cached=1"));
    }

    [Fact]
    public async Task TrashingRewritesTheChainUpToTheRootAndMovesTheDocumentToTheTrash()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.AddDocument("doc-2", "Workout Tue");

        await sync.TrashAsync("doc-1");

        Assert.Contains("\"parent\":\"trash\"", cloud.MetadataOf("doc-1"));
        Assert.Contains("\"lastModified\":\"1700000000000\"", cloud.MetadataOf("doc-1"));
        Assert.DoesNotContain("trash", cloud.MetadataOf("doc-2"));
        Assert.Equal(8, cloud.Generation);
        Assert.Equal(["doc-2"], (await sync.ListAsync()).Select(doc => doc.Id));
        // Every blob it wrote is named by the hash of what it holds, or of its entries for an index.
        foreach (var (hash, bytes) in cloud.Blobs)
        {
            var asIndex = BlobIndex.TryParse(Encoding.UTF8.GetString(bytes));
            Assert.True(hash == FakeSyncCloud.Sha(bytes) || (asIndex is not null && asIndex.Hash() == hash), "a blob is stored under a hash that is not its own");
        }

        Assert.All(cloud.Calls.Where(call => call.Method == "PUT" && call.Path.Contains("/files/")), call => Assert.NotNull(call.FileName));
    }

    [Fact]
    public async Task ARootThatMovedIsReadAgainAndTheChainBuiltOnTheNewOne()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.RootConflicts = 1;

        await sync.TrashAsync("doc-1");

        Assert.Contains("\"parent\":\"trash\"", cloud.MetadataOf("doc-1"));
        Assert.Contains(lines, line => line.Line.Contains("the root moved under it (attempt 1 of 3)"));
        Assert.Contains(lines, line => line.Line.Contains("trash: ok attempts=2"));
    }

    [Fact]
    public async Task ADocumentThatIsNotThereIsANotFound()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => sync.TrashAsync("nope"));

        Assert.Equal(HttpStatusCode.NotFound, failure.StatusCode);
    }

    [Fact]
    public async Task APageWithNoStrokesIsReadBackAsItsPdf()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");

        var doc = await sync.DownloadByTitleAsync("workout mon");

        Assert.StartsWith("%PDF", Encoding.UTF8.GetString(doc!.PdfBytes));
        Assert.Null(await sync.DownloadByTitleAsync("missing"));
    }

    [Fact]
    public async Task APageWithPenStrokesIsRefusedNotReturnedAsBlank()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon", strokePages: 2);

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => sync.DownloadByTitleAsync("Workout Mon"));

        Assert.Equal(HttpStatusCode.NotImplemented, failure.StatusCode);
        Assert.Contains(lines, line => line.Problem && line.Line.Contains("strokePages=2"));
    }

    [Fact]
    public async Task AFailureNamesTheStepAndStatusButNeverATitleOrAnId()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "A private title");
        cloud.SyncRootStatus = HttpStatusCode.Forbidden;

        await Assert.ThrowsAsync<HttpRequestException>(() => sync.ListAsync());

        var failure = Assert.Single(lines, line => line.Problem).Line;
        Assert.StartsWith("REMARKABLE sync root: HTTP 403 Forbidden [GET /sync/v3/root] headers{", failure);
        Assert.EndsWith("body \"{\"error\":\"nope\"}\"", failure);
        Assert.DoesNotContain(lines, line => line.Line.Contains("private") || line.Line.Contains("doc-1"));
    }

    [Fact]
    public async Task StorageFallsBackToSyncWhenTheDocumentRouteRefusesAndSaysSoOnce()
    {
        var cloud = new FakeSyncCloud();
        cloud.AddDocument("doc-1", "Workout Mon");
        var lines = new List<(bool, string)>();
        var http = new HttpClient(cloud);
        var auth = new StubAuthProvider();
        var client = new RemarkableStorageClient(http, auth, new RemarkableSyncClient(http, auth, (p, l) => lines.Add((p, l))), new RouteMemory(), (p, l) => lines.Add((p, l)));

        var first = await client.ListRecent();
        var second = await client.ListRecent();
        await client.MoveToTrash("doc-1");

        Assert.Equal("Workout Mon", Assert.Single(first).Title);
        Assert.Single(second);
        Assert.Empty(await client.ListRecent());
        Assert.Single(lines, line => line.Item2.StartsWith("REMARKABLE document-route list: HTTP 405"));
        Assert.Equal(1, cloud.Calls.Count(call => call.Path == "/doc/v2/files")); // asked once, then remembered
    }

    [Fact]
    public async Task WhenTheSyncRouteFailsToTheCallerSeesTheDocumentRoutesRefusalSoDeliveryStillGoesOn()
    {
        var cloud = new FakeSyncCloud { SyncRootStatus = HttpStatusCode.NotFound };
        var http = new HttpClient(cloud);
        var auth = new StubAuthProvider();
        var client = new RemarkableStorageClient(http, auth, new RemarkableSyncClient(http, auth), new RouteMemory());

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.ListRecent());

        Assert.Equal(HttpStatusCode.MethodNotAllowed, failure.StatusCode);
        Assert.IsType<HttpRequestException>(failure.InnerException);
    }

    [Fact]
    public async Task WithoutASyncClientTheDocumentRouteIsTheOnlyRoute()
    {
        var cloud = new FakeSyncCloud();
        var client = new RemarkableStorageClient(new HttpClient(cloud), new StubAuthProvider());

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => client.ListRecent());

        Assert.Equal(HttpStatusCode.MethodNotAllowed, failure.StatusCode);
        Assert.DoesNotContain(cloud.Calls, call => call.Path.StartsWith("/sync"));
    }

    [Fact]
    public void TheRouteMemoryForgetsAfterItsLifetime()
    {
        var now = DateTimeOffset.UtcNow;
        var memory = new RouteMemory(() => now);

        Assert.True(memory.Refuse(new HttpRequestException("x", null, HttpStatusCode.MethodNotAllowed)));
        Assert.False(memory.Refuse(new HttpRequestException("x", null, HttpStatusCode.MethodNotAllowed)));
        Assert.NotNull(memory.Refusal);
        now += RouteMemory.Lifetime + TimeSpan.FromMinutes(1);
        Assert.Null(memory.Refusal);
    }
}
