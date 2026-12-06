using System.Net;
using System.Text;
using System.Text.Json;
using Storyworthtelling.Remarkable.Tests.Support;

namespace Storyworthtelling.Remarkable.Tests;

public class RemarkableStorageClientTests
{
    private const string UploadUrl = "https://internal.cloud.remarkable.com/doc/v2/files";

    private static (RemarkableStorageClient Client, RecordingHandler Handler) Create(params HttpResponseMessage[] responses)
    {
        var handler = new RecordingHandler(responses);
        var client = new RemarkableStorageClient(new HttpClient(handler), new StubAuthProvider());
        return (client, handler);
    }

    private static JsonElement DecodeMeta(HttpRequestMessage request)
    {
        var meta = request.Headers.GetValues("rm-meta").Single();
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(meta));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    [Fact]
    public async Task Upload_PostsToRoot_WithTitle_AndPdfBody()
    {
        var (client, handler) = Create(RecordingHandler.Ok());

        await client.Upload("NYT Crossword 2026-04-30", [37, 80, 68, 70], null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(UploadUrl, request.RequestUri!.ToString());
        Assert.Equal("Bearer", request.Headers.Authorization!.Scheme);
        Assert.Equal("fake-user-token", request.Headers.Authorization.Parameter);

        var meta = DecodeMeta(request);
        Assert.Equal("NYT Crossword 2026-04-30", meta.GetProperty("file_name").GetString());
        // Root delivery — no parent, byte-identical to the original behavior.
        Assert.False(meta.TryGetProperty("parent", out _));
    }

    // Efficiency audit §18: the upload took the whole PDF as one array, and the Android stack kept a second copy.
    // A file is now streamed from where it lies, with its length stated, so neither copy is made.
    [Fact]
    public async Task Upload_StreamsAFileWithItsLength()
    {
        var (client, handler) = Create(RecordingHandler.Ok());
        await using var file = new MemoryStream([37, 80, 68, 70, 45]);

        await client.Upload("Invented report", file, file.Length, null, CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.IsType<StreamContent>(request.Content);
        Assert.Equal(5, request.Content!.Headers.ContentLength);
        Assert.Equal("application/pdf", request.Content.Headers.ContentType!.MediaType);
        Assert.Equal("%PDF-", handler.Bodies.Single());
    }

    [Fact]
    public async Task Upload_RefusesAnOversizedStreamBeforeSending()
    {
        var (client, handler) = Create(RecordingHandler.Ok());
        await using var file = new MemoryStream([1]);

        await Assert.ThrowsAsync<RemarkableRefusedException>(() =>
            client.Upload("Invented report", file, RemarkableLimits.MaxBytes + 1, null, CancellationToken.None));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Upload_IntoAFolder_SetsParentInRmMeta()
    {
        var (client, handler) = Create(RecordingHandler.Ok());

        await client.Upload("Book — Draft 2 — Analysis", [1, 2, 3], "folder-123", CancellationToken.None);

        var meta = DecodeMeta(handler.Requests.Single());
        Assert.Equal("folder-123", meta.GetProperty("parent").GetString());
    }

    [Fact]
    public async Task Upload_Throws_OnNonSuccess()
    {
        var (client, _) = Create(new HttpResponseMessage(HttpStatusCode.Unauthorized));

        await Assert.ThrowsAsync<HttpRequestException>(() => client.Upload("Test", [1, 2, 3], null, CancellationToken.None));
    }

    [Fact]
    public async Task Upload_Throws_IncludingStatusAndResponseBody()
    {
        // The reMarkable cloud explains a refusal in the body; the exception must carry it so a device-side
        // failure (D-04) is diagnosable instead of a bare status code.
        var response = new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)
        {
            Content = new StringContent("{\"message\":\"method not allowed on this route\"}"),
        };
        var (client, _) = Create(response);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.Upload("Test", [1, 2, 3], null, CancellationToken.None));

        Assert.Equal(HttpStatusCode.MethodNotAllowed, ex.StatusCode);
        Assert.Contains("405", ex.Message);
        Assert.Contains("method not allowed on this route", ex.Message);
        Assert.Contains("Test", ex.Message);
    }

    [Fact]
    public async Task ARefusedList_NamesTheMethodTheRouteAndWhatTheServiceAllows()
    {
        // A 405 says which methods the route does take in its Allow header; the failure line carries it, with the
        // request's method and route (a document id replaced), so the next log shows what the service accepts.
        var response = new HttpResponseMessage(HttpStatusCode.MethodNotAllowed) { Content = new StringContent("no") };
        response.Content.Headers.Allow.Add("POST");
        response.Content.Headers.Allow.Add("OPTIONS");
        var (client, _) = Create(response);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.ListRecent());

        Assert.Contains("GET /doc/v2/files", ex.Message);
        Assert.Contains("allows POST, OPTIONS", ex.Message);
    }

    [Fact]
    public async Task ARefusedRequest_NeverCarriesADocumentIdInItsRoute()
    {
        var response = new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("no") };
        var (client, _) = Create(response);

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.MoveToTrash("0f8fad5b-d9cb-469f-a165-70867728950e"));

        Assert.Contains("DELETE /doc/v2/files/{id}", ex.Message);
        Assert.DoesNotContain("0f8fad5b", ex.Message.Replace("for '0f8fad5b-d9cb-469f-a165-70867728950e'", ""));
    }

    [Fact]
    public async Task EnsureFolder_ReturnsExistingCollection_WithoutCreating()
    {
        // The listing already contains a "Canonizer" collection — reuse it, no second (create) request.
        var listing = RecordingHandler.Ok(
            "[{\"id\":\"col-1\",\"file_name\":\"Canonizer\",\"type\":\"CollectionType\"}," +
            "{\"id\":\"doc-1\",\"file_name\":\"Canonizer\",\"type\":\"DocumentType\"}]");
        var (client, handler) = Create(listing);

        var id = await client.EnsureFolder("Canonizer", CancellationToken.None);

        Assert.Equal("col-1", id);                       // the collection, not the same-named document
        Assert.Single(handler.Requests);                 // only the GET listing, no create POST
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
    }

    [Fact]
    public async Task EnsureFolder_CreatesCollection_WhenAbsent()
    {
        // First response: an empty listing. Second: the create response carrying the new id.
        var (client, handler) = Create(RecordingHandler.Ok("[]"), RecordingHandler.Ok("{\"id\":\"new-col\"}"));

        var id = await client.EnsureFolder("Canonizer", CancellationToken.None);

        Assert.Equal("new-col", id);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(HttpMethod.Get, handler.Requests[0].Method);
        Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
        var meta = DecodeMeta(handler.Requests[1]);
        Assert.Equal("Canonizer", meta.GetProperty("file_name").GetString());
        Assert.Equal("collection", meta.GetProperty("type").GetString());
    }
}
