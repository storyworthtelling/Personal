using System.Net;
using System.Text;
using System.Text.Json;
using Folio.Domain.Revising;
using Folio.Infrastructure.External;
using Google.Apis.Http;

namespace Folio.Tests.External;

// The Folio card, boards 5 and 6: only the changed words are written into the Doc, at the Doc's own indices,
// under the revision Folio read; a passage that changed in the Doc meanwhile is not written at all.
public class GoogleManuscriptDocTests
{
    private const string Opening = "The yard was empty.\n";
    private const string Marked = "She whispered the word and the door unbarred.\n";

    [Fact]
    public async Task ReadingGivesTheTextAsStoredAndTheRevision()
    {
        var google = new FakeDocs(Opening, Marked);

        var doc = await Client(google).ReadAsync("doc-1", "token", CancellationToken.None);

        Assert.Equal(Opening + Marked, doc.Text);
        Assert.Equal("rev-1", doc.RevisionId);
    }

    [Fact]
    public async Task OnlyTheChangedWordIsWrittenAtItsIndexUnderTheRevisionRead()
    {
        var google = new FakeDocs(Opening, Marked);
        var before = Opening + Marked;
        var after = before.Replace("unbarred", "gave", StringComparison.Ordinal);

        var write = await Client(google).WriteAsync("doc-1", "token", before, after, CancellationToken.None);

        Assert.Equal(DocWriteOutcome.Written, write.Outcome);
        Assert.Equal(after, write.Text);
        var batch = Assert.Single(google.Batches);
        Assert.Equal("rev-1", batch.GetProperty("writeControl").GetProperty("requiredRevisionId").GetString());
        var requests = batch.GetProperty("requests").EnumerateArray().ToList();
        // The Doc starts its first paragraph at index 1; "unbarred" is that many characters further on.
        var at = 1 + (Opening + Marked).IndexOf("unbarred", StringComparison.Ordinal);
        Assert.Equal(at, requests[0].GetProperty("deleteContentRange").GetProperty("range").GetProperty("startIndex").GetInt32());
        Assert.Equal(at + 8, requests[0].GetProperty("deleteContentRange").GetProperty("range").GetProperty("endIndex").GetInt32());
        Assert.Equal(at, requests[1].GetProperty("insertText").GetProperty("location").GetProperty("index").GetInt32());
        Assert.Equal("gave", requests[1].GetProperty("insertText").GetProperty("text").GetString());
    }

    [Fact]
    public async Task AWordTypedInTheDocElsewhereIsKeptAndTheChangeStillLands()
    {
        // The phone read the Doc, then someone added a line at the top in the Doc itself.
        var google = new FakeDocs("A new first line.\n", Opening, Marked);
        var before = Opening + Marked;
        var after = before.Replace("empty", "cold", StringComparison.Ordinal);

        var write = await Client(google).WriteAsync("doc-1", "token", before, after, CancellationToken.None);

        Assert.Equal(DocWriteOutcome.Written, write.Outcome);
        Assert.Equal("A new first line.\n" + after, write.Text);
    }

    [Fact]
    public async Task APassageThatChangedInTheDocIsNotWritten()
    {
        var google = new FakeDocs(Opening, "She spoke the word and the gate swung open.\n");
        var before = Opening + Marked;
        var after = before.Replace("unbarred", "gave", StringComparison.Ordinal);

        var write = await Client(google).WriteAsync("doc-1", "token", before, after, CancellationToken.None);

        Assert.Equal(DocWriteOutcome.NotPlaced, write.Outcome);
        Assert.Empty(google.Batches);
    }

    [Fact]
    public async Task AGoogleDocIsWritableAndAWordFileIsNot()
    {
        Assert.Equal(DocKind.GoogleDoc, await Client(new FakeDocs(Opening) { Mime = "application/vnd.google-apps.document" }).KindAsync("doc-1", "token", CancellationToken.None));
        Assert.Equal(DocKind.File, await Client(new FakeDocs(Opening) { Mime = "application/vnd.openxmlformats-officedocument.wordprocessingml.document" }).KindAsync("doc-1", "token", CancellationToken.None));
    }

    [Fact]
    public async Task ConvertingCopiesTheFileBesideItAsAGoogleDoc()
    {
        var google = new FakeDocs(Opening);

        var (id, name) = await Client(google).ConvertAsync("doc-1", "token", CancellationToken.None);

        Assert.Equal("doc-2", id);
        Assert.Equal("The Glassmaker", name);
        var copy = Assert.Single(google.Copies);
        Assert.Equal("application/vnd.google-apps.document", copy.GetProperty("mimeType").GetString());
        Assert.Equal("folder-1", copy.GetProperty("parents")[0].GetString());
    }

    private static GoogleManuscriptDoc Client(FakeDocs google) => new(new Factory(google));

    private sealed class FakeDocs(params string[] paragraphs) : HttpMessageHandler
    {
        public List<JsonElement> Batches { get; } = [];

        public List<JsonElement> Copies { get; } = [];

        public string Mime { get; init; } = "application/vnd.google-apps.document";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith(":batchUpdate", StringComparison.Ordinal))
            {
                Batches.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone());
                return Json("{\"documentId\":\"doc-1\"}");
            }

            if (path.EndsWith("/copy", StringComparison.Ordinal))
            {
                Copies.Add(JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement.Clone());
                return Json("{\"id\":\"doc-2\",\"name\":\"The Glassmaker\"}");
            }

            if (path.Contains("/drive/", StringComparison.Ordinal))
                return Json($"{{\"mimeType\":\"{Mime}\",\"name\":\"The Glassmaker.docx\",\"parents\":[\"folder-1\"]}}");

            return Json(Document());
        }

        private string Document()
        {
            var content = new List<object> { new { endIndex = 1, sectionBreak = new { } } };
            var at = 1;
            foreach (var paragraph in paragraphs)
            {
                content.Add(new
                {
                    startIndex = at,
                    endIndex = at + paragraph.Length,
                    paragraph = new { elements = new[] { new { startIndex = at, endIndex = at + paragraph.Length, textRun = new { content = paragraph } } } },
                });
                at += paragraph.Length;
            }

            return JsonSerializer.Serialize(new { documentId = "doc-1", revisionId = "rev-1", body = new { content } });
        }

        private static HttpResponseMessage Json(string body) =>
            new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private sealed class Factory(HttpMessageHandler handler) : HttpClientFactory
    {
        protected override HttpMessageHandler CreateHandler(CreateHttpClientArgs args) => handler;
    }
}
