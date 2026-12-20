using System.Net;
using System.Text;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Handwriting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>The month picture's Claude and Gemini halves over a fake network.</summary>
public class MonthPictureClientsTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add((request, request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static string ClaudeReply(string text) =>
        """{"id":"msg_1","type":"message","role":"assistant","content":[{"type":"text","text":""" +
        System.Text.Json.JsonSerializer.Serialize(text) +
        """}],"stop_reason":"end_turn","usage":{"input_tokens":10,"output_tokens":5}}""";

    [Fact]
    public async Task ClaudeIsAskedForTheSubjectsOnTheFastTier()
    {
        var handler = new Handler(HttpStatusCode.OK, ClaudeReply("""{"subjects":["a piano recital","snow"]}"""));
        var reader = new ClaudeMonthSubjects(new HttpClient(handler), Options.Create(new AnthropicOptions { ApiKey = "test-key" }));

        var subjects = await reader.Read(new DateOnly(2026, 12, 20), ["Piano recital"], CancellationToken.None);

        Assert.Equal(["a piano recital", "snow"], subjects);
        Assert.Contains(Storyworthtelling.Voice.Claude.ClaudeModels.Fast, handler.Sent.Single().Body);
        Assert.Contains("- Piano recital", handler.Sent.Single().Body);
    }

    [Fact]
    public async Task NoKeyOrAFailureIsNoSubjects()
    {
        var none = new ClaudeMonthSubjects(new HttpClient(new Handler(HttpStatusCode.OK, ClaudeReply("{}"))), Options.Create(new AnthropicOptions()));
        Assert.Empty(await none.Read(new DateOnly(2026, 12, 20), ["Piano recital"], CancellationToken.None));

        var refused = new ClaudeMonthSubjects(new HttpClient(new Handler(HttpStatusCode.InternalServerError, "{}")), Options.Create(new AnthropicOptions { ApiKey = "test-key" }));
        Assert.Empty(await refused.Read(new DateOnly(2026, 12, 20), ["Piano recital"], CancellationToken.None));
    }

    [Fact]
    public async Task GeminiPaintsWithTheKeyInAHeaderAndHandsBackThePicture()
    {
        var picture = Convert.ToBase64String([1, 2, 3]);
        var handler = new Handler(HttpStatusCode.OK, """{"candidates":[{"content":{"parts":[{"inlineData":{"mimeType":"image/png","data":"PIC"}}]}}]}""".Replace("PIC", picture));
        var painter = new GeminiMonthPainter(new HttpClient(handler), () => "gemini-test-key");

        var painting = await painter.Paint("a prompt", CancellationToken.None);

        Assert.Equal([1, 2, 3], painting.Picture);
        var (request, body) = handler.Sent.Single();
        Assert.Equal("gemini-test-key", request.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("gemini-test-key", request.RequestUri!.ToString());
        Assert.Contains(GeminiMonthPainter.Model, request.RequestUri.ToString());
        Assert.Contains("a prompt", body);
        Assert.Contains("\"aspectRatio\":\"3:2\"", body);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}", "Gemini refused the key")]
    [InlineData(HttpStatusCode.TooManyRequests, "{}", "Gemini is busy (429)")]
    [InlineData(HttpStatusCode.OK, """{"candidates":[]}""", "Gemini sent no picture")]
    public async Task AGeminiFailureSaysWhy(HttpStatusCode status, string body, string why)
    {
        var painter = new GeminiMonthPainter(new HttpClient(new Handler(status, body)), () => "gemini-test-key");

        var painting = await painter.Paint("a prompt", CancellationToken.None);

        Assert.Null(painting.Picture);
        Assert.Equal(why, painting.Why);
    }

    [Fact]
    public async Task NoGeminiKeyAsksNothing()
    {
        var handler = new Handler(HttpStatusCode.OK, "{}");

        var painting = await new GeminiMonthPainter(new HttpClient(handler), () => null).Paint("a prompt", CancellationToken.None);

        Assert.Equal("no Gemini key in the vault", painting.Why);
        Assert.Empty(handler.Sent);
    }
}
