using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Foreword.Domain.Post;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Post;
using Xunit;

namespace Foreword.Tests.Post;

public class UndoMarkReaderTests
{
    private static ClaudeUndoMarkReader Reader(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHandler(respond)), Options.Create(new AnthropicOptions { ApiKey = "key", Model = "m" }));

    private static HttpResponseMessage Reply(string text) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""{"content":[{"type":"text","text":{{JsonSerializer.Serialize(text)}}}]}"""),
        };

    [Fact]
    public async Task TheReplyComesBackForParsing()
    {
        var reply = await Reader(_ => Reply("""{"marked":[2]}""")).ReadAsync([37, 80, 68, 70], 3, CancellationToken.None);

        Assert.Equal(["b"], UndoMarks.Parse(reply, new ShownPostLines(new DateOnly(2026, 12, 12), ["a", "b", "c"])));
    }

    [Fact]
    public async Task TheRequestSendsTheStripsRulesAndHowManyBoxesThereAre()
    {
        string? body = null;
        await Reader(request =>
        {
            body = request.Content!.ReadAsStringAsync().Result;
            return Reply("""{"marked":[]}""");
        }).ReadAsync([37, 80, 68, 70], 4, CancellationToken.None);

        Assert.Contains("Added by Post", body);
        Assert.Contains("4 numbered boxes", body);
        Assert.Contains("only", body);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
