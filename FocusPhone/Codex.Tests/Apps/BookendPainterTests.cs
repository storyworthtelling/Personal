using System.Net;
using System.Text.Json;
using Codex.Domain.Apps;
using Codex.Infrastructure.Apps;
using Xunit;

namespace Codex.Tests.Apps;

/// <summary>
/// The two calls behind a bookend painted on the phone: Gemini paints it from the approved prompt, and
/// Claude looks at the bookend as a whole. Both degrade to nothing rather than throw, so a shelf keeps
/// its drawn glyph whenever either fails.
/// </summary>
public class BookendPainterTests
{
    private const string GeminiUrl =
        "https://generativelanguage.googleapis.com/v1beta/models/gemini-3-pro-image:generateContent";

    private const string ClaudeUrl = "https://api.anthropic.com/v1/messages";

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private static string ImageReply(byte[] bytes) => JsonSerializer.Serialize(new
    {
        candidates = new[]
        {
            new { content = new { parts = new object[] { new { inlineData = new { mimeType = "image/png", data = Convert.ToBase64String(bytes) } } } } },
        },
    });

    private static string ClaudeReply(string text) =>
        JsonSerializer.Serialize(new { content = new[] { new { type = "text", text } } });

    [Fact]
    public async Task GeminiPaintsTheApprovedPromptWithTheKeyInAHeader()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(GeminiUrl, ImageReply(Png));
        var lines = new List<string>();

        var bytes = await new BookendPaintClient(new HttpClient(handler), () => "gm-test", log: lines.Add)
            .PaintAsync("Garden", CancellationToken.None);

        Assert.Equal(Png, bytes);
        var request = handler.Requests.Single();
        Assert.Equal("gm-test", request.Headers.GetValues("x-goog-api-key").Single());
        Assert.DoesNotContain("gm-test", request.RequestUri!.AbsoluteUri);
        using var body = JsonDocument.Parse(handler.RequestBodies.Single()!);
        var prompt = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString();
        Assert.Equal(BookendPaintPrompt.For("Garden"), prompt);
        Assert.Equal("2:3", body.RootElement.GetProperty("generationConfig").GetProperty("imageConfig").GetProperty("aspectRatio").GetString());
        Assert.Empty(lines);
    }

    [Fact]
    public async Task NoGeminiKeyPaintsNothingAndAsksNobody()
    {
        var handler = new FakeHttpMessageHandler();

        var bytes = await new BookendPaintClient(new HttpClient(handler), () => "").PaintAsync("Garden", CancellationToken.None);

        Assert.Null(bytes);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ARefusedKeyIsMarkedAndLoggedWithoutTheShelfOrTheKey()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(GeminiUrl, "{\"error\":{\"status\":\"PERMISSION_DENIED\"}}", status: HttpStatusCode.Forbidden);
        var health = new RecordingHealth();
        var lines = new List<string>();

        var bytes = await new BookendPaintClient(new HttpClient(handler), () => "gm-test", health, lines.Add)
            .PaintAsync("Garden", CancellationToken.None);

        Assert.Null(bytes);
        Assert.Equal(["failing gemini"], health.Marks);
        var line = Assert.Single(lines);
        Assert.Contains("403", line);
        Assert.DoesNotContain("Garden", line);
        Assert.DoesNotContain("gm-test", line);
    }

    [Fact]
    public async Task AReplyWithNoPictureIsNothing()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(GeminiUrl, "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"Sorry\"}]}}]}");
        var health = new RecordingHealth();

        var bytes = await new BookendPaintClient(new HttpClient(handler), () => "gm-test", health)
            .PaintAsync("Garden", CancellationToken.None);

        Assert.Null(bytes);
        Assert.Equal(["ok gemini"], health.Marks);
    }

    [Fact]
    public async Task ClaudeIsShownThePictureAndAskedAboutTheBookendAsAWhole()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(ClaudeUrl, ClaudeReply("{\"braceOnRight\":true,\"plinthLevel\":true,\"frontOn\":true,\"noWordsOrFaces\":true}"));

        var verdict = await new BookendFrameJudge(new HttpClient(handler), () => "sk-test", "claude-haiku-5-5")
            .JudgeAsync(Png, CancellationToken.None);

        Assert.True(verdict.Passes);
        var body = handler.RequestBodies.Single()!;
        Assert.Contains(Convert.ToBase64String(Png), body);
        Assert.Contains("braceOnRight", body);
        Assert.Contains("image/png", body);
    }

    [Fact]
    public async Task AJudgeThatCannotBeAskedFailsThePainting()
    {
        var handler = new FakeHttpMessageHandler();
        handler.Respond(ClaudeUrl, "down", status: HttpStatusCode.InternalServerError);
        var lines = new List<string>();

        var verdict = await new BookendFrameJudge(new HttpClient(handler), () => "sk-test", "claude-haiku-5-5", log: lines.Add)
            .JudgeAsync(Png, CancellationToken.None);

        Assert.False(verdict.Passes);
        Assert.Single(lines);
    }

    [Fact]
    public async Task NoClaudeKeyFailsThePaintingWithoutAsking()
    {
        var handler = new FakeHttpMessageHandler();

        var verdict = await new BookendFrameJudge(new HttpClient(handler), () => "", "claude-haiku-5-5")
            .JudgeAsync(Png, CancellationToken.None);

        Assert.False(verdict.Passes);
        Assert.Empty(handler.Requests);
    }

    private sealed class RecordingHealth : Storyworthtelling.Voice.Health.ICredentialHealthSink
    {
        public List<string> Marks { get; } = [];

        public void MarkOk(string credentialId) => Marks.Add("ok " + credentialId);

        public void MarkFailing(string credentialId, string message) => Marks.Add("failing " + credentialId);
    }
}
