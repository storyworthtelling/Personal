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
    public void ADocumentIndexIsNamedByItsSortedEntriesHashes()
    {
        var a = new IndexEntry(new string('a', 64), "0", "b.metadata", 0, 5);
        var b = new IndexEntry(new string('b', 64), "0", "a.pdf", 0, 9);
        var index = new BlobIndex([a, b]);

        Assert.Equal(["a.pdf", "b.metadata"], index.Entries.Select(entry => entry.Id));
        Assert.Equal($"3\n{b.Hash}:0:a.pdf:0:9\n{a.Hash}:0:b.metadata:0:5\n", index.DocumentText());
        Assert.Equal(FakeSyncCloud.Sha(Convert.FromHexString(b.Hash).Concat(Convert.FromHexString(a.Hash)).ToArray()), index.DocumentHash());
    }

    // The cloud takes no other root: schema 4, sorted, every entry's kind 0, named by the hash of the text itself.
    [Fact]
    public void ARootIsAlwaysWrittenAsSchemaFourAndNamedByItsText()
    {
        var hash = new string('c', 64);
        var read = BlobIndex.TryParse($"3\n{hash}:80000000:doc-b:3:30\n{hash}:80000000:doc-a:2:12\n")!;

        Assert.Equal($"4\n0:.:2:42\n{hash}:0:doc-a:2:12\n{hash}:0:doc-b:3:30\n", read.RootText());
        Assert.Equal(FakeSyncCloud.Sha(Encoding.UTF8.GetBytes(read.RootText())), read.RootHash());
    }

    [Fact]
    public void AnIndexIsReadInEitherSchemaWhoeverOwnsTheHeaderLine()
    {
        var line = $"{new string('c', 64)}:0:doc.pdf:0:30\n";

        Assert.Single(BlobIndex.TryParse("3\n" + line)!.Entries);
        Assert.Single(BlobIndex.TryParse("4\n0:.:1:30\n" + line)!.Entries);
        Assert.Single(BlobIndex.TryParse("4\n0:some-document-id:1:30\n" + line)!.Entries);
        Assert.Null(BlobIndex.TryParse("9\n"));
        Assert.Null(BlobIndex.TryParse("3\nnot:an:index\n"));
        // A header that counts more entries than arrived is a cut-off index: writing it back would drop documents.
        Assert.Null(BlobIndex.TryParse("4\n0:.:2:60\n" + line));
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

    // The live cloud's 400, logged in the week of 20 Dec 2026: a blob is only read under the name it was stored with.
    [Fact]
    public async Task EveryBlobIsAskedForByTheNameItWasStoredUnder()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");

        await sync.DownloadByTitleAsync("Workout Mon");

        Assert.Equal(["root.docSchema", "doc-1.docSchema", "doc-1.metadata", "doc-1.docSchema", "doc-1.pdf"],
            cloud.Calls.Where(call => call.Path.StartsWith("/sync/v3/files/")).Select(call => call.FileName));
    }

    // Weeks of refused replacements left several documents of one name on the tablet: the newest is the one written on.
    [Fact]
    public async Task OfSeveralDocumentsWithOneTitleTheNewestIsRead()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Worksheet", lastModified: "1000");
        cloud.AddDocument("doc-2", "Worksheet", lastModified: "3000");
        cloud.AddDocument("doc-3", "Worksheet", lastModified: "2000");

        Assert.Equal("doc-2", (await sync.DownloadByTitleAsync("Worksheet"))!.Id);
        Assert.Equal(["doc-2", "doc-3", "doc-1"], (await sync.ListAsync()).Select(doc => doc.Id));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task TrashingRewritesTheChainUpToTheRootAndMovesTheDocumentToTheTrash(int schema)
    {
        var (sync, cloud, _) = Make();
        cloud.Schema = schema;
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.AddDocument("doc-2", "Workout Tue");

        await sync.TrashAsync("doc-1");

        Assert.Contains("\"parent\":\"trash\"", cloud.MetadataOf("doc-1"));
        Assert.Contains("\"lastModified\":\"1700000000000\"", cloud.MetadataOf("doc-1"));
        Assert.DoesNotContain("trash", cloud.MetadataOf("doc-2"));
        Assert.Equal(8, cloud.Generation);
        Assert.Equal(["doc-2"], (await sync.ListAsync()).Select(doc => doc.Id));
        Assert.StartsWith("4\n", cloud.RootText); // whatever schema it was read in
        // Every blob it wrote is named by the hash of what it holds, or of its entries for a document's index.
        foreach (var (hash, bytes) in cloud.Blobs)
        {
            var asIndex = BlobIndex.TryParse(Encoding.UTF8.GetString(bytes));
            Assert.True(hash == FakeSyncCloud.Sha(bytes) || (asIndex is not null && asIndex.DocumentHash() == hash), "a blob is stored under a hash that is not its own");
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

    // The first listing the live cloud answered (26 Dec 2026) read 22 documents of 190 and said nothing about the rest.
    [Fact]
    public async Task APartialListingSaysWhyTheRestWereNotRead()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.AddDocument("doc-2", "An invented title", withMetadata: false);
        cloud.AddDocument("doc-3", "Another invented title", withMetadata: false);
        cloud.AddDocument("doc-4", "A third invented title", metadata: "not json");

        Assert.Single(await sync.ListAsync());

        var line = Assert.Single(lines, item => item.Line.StartsWith("REMARKABLE sync list: partial")).Line;
        Assert.Contains("2x document index has no metadata file", line);
        Assert.Contains("1x System.Text.Json.JsonReaderException", line);
        Assert.DoesNotContain("invented", line);
        Assert.DoesNotContain("doc-", line);
    }

    // "Not on the tablet" is only true of a listing that was read whole.
    [Fact]
    public async Task ATitleMissingFromAPartialListingIsNotCalledAbsent()
    {
        var (sync, cloud, _) = Make();
        cloud.AddDocument("doc-1", "Workout Mon");
        cloud.AddDocument("doc-2", "Worksheet", metadata: "not json");

        await Assert.ThrowsAsync<HttpRequestException>(() => sync.DownloadByTitleAsync("Worksheet"));
        Assert.NotNull(await sync.DownloadByTitleAsync("Workout Mon"));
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
    public async Task APageWithPenStrokesComesBackWithThemDrawn()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon", pdf: InkFixtures.Pdf(2), content: InkFixtures.Content(("page-a", 0), ("page-b", 1)),
            ink: new Dictionary<string, byte[]> { ["page-b"] = InkFixtures.File(InkFixtures.Line((-100, 300), (100, 300))) });

        var doc = await sync.DownloadByTitleAsync("Workout Mon");

        Assert.Equal([0, 1], InkFixtures.PathsPerPage(doc!.PdfBytes));
        Assert.Contains(lines, line => !line.Problem && line.Line.EndsWith("inkPages=1 marks=1 unplaced=0"));
    }

    // Handing back the printed page alone would read as "nothing was written", so ink that can't be read is a refusal.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InkThatCannotBeReadIsRefusedNotReturnedAsBlank(bool withContent)
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "Workout Mon", pdf: InkFixtures.Pdf(1), content: withContent ? InkFixtures.Content(("page-a", 0)) : null,
            ink: new Dictionary<string, byte[]> { ["page-a"] = [1, 2, 3] });

        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => sync.DownloadByTitleAsync("Workout Mon"));

        Assert.Equal(HttpStatusCode.NotImplemented, failure.StatusCode);
        Assert.Contains(lines, line => line.Problem && line.Line.StartsWith("REMARKABLE sync read: ink not readable"));
    }

    [Fact]
    public async Task AFailureNamesTheStepAndStatusButNeverATitleOrAnId()
    {
        var (sync, cloud, lines) = Make();
        cloud.AddDocument("doc-1", "A private title");
        cloud.SyncRootStatus = HttpStatusCode.Forbidden;

        await Assert.ThrowsAsync<HttpRequestException>(() => sync.ListAsync());

        var failure = Assert.Single(lines, line => line.Problem).Line;
        Assert.StartsWith("REMARKABLE sync root: HTTP 403 Forbidden [GET /sync/v4/root] headers{", failure);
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
