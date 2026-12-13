using Xunit;
using Codex.Domain.Calls;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Post;

namespace Codex.Tests.Calls;

public class CallerBriefClientTests
{
    private const string Claude = "https://api.anthropic.com/v1/messages";
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 18, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<CallerMessage> Week =
    [
        new(TimelineItemKind.Message, true, Now.AddHours(-3), null, "Can you call me about Saturday?", Filed: true),
    ];

    private static (CallerBriefClient Client, FakeHttpMessageHandler Handler) Client(string text, string key = "test-key")
    {
        var handler = new FakeHttpMessageHandler();
        var json = System.Text.Json.JsonSerializer.Serialize(text);
        handler.Respond(Claude, "{\"id\":\"m\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" + json + "}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}");
        var client = new CallerBriefClient(
            new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = key }));
        return (client, handler);
    }

    [Fact]
    public async Task AWeekBecomesASummary()
    {
        var (client, _) = Client("Robin wants to talk about Saturday.");
        var (summary, outcome) = await client.SummariseAsync("Robin Ash", Week, Now);
        Assert.Equal(CallerBriefOutcome.Written, outcome);
        Assert.Equal("Robin wants to talk about Saturday.", summary);
    }

    [Fact]
    public async Task NoKeyWritesNothing()
    {
        var (client, _) = Client("Anything.", key: "");
        var (summary, outcome) = await client.SummariseAsync("Robin Ash", Week, Now);
        Assert.Null(summary);
        Assert.Equal(CallerBriefOutcome.NoKey, outcome);
    }

    [Fact]
    public async Task AnEmptyWeekAsksNothing()
    {
        var (client, _) = Client("Anything.");
        var (summary, outcome) = await client.SummariseAsync("Robin Ash", [], Now);
        Assert.Null(summary);
        Assert.Equal(CallerBriefOutcome.None, outcome);
    }

    [Fact]
    public async Task AnEmptyReplyIsAFailure()
    {
        var (client, _) = Client("   ");
        var (_, outcome) = await client.SummariseAsync("Robin Ash", Week, Now);
        Assert.Equal(CallerBriefOutcome.Failed, outcome);
    }
}
