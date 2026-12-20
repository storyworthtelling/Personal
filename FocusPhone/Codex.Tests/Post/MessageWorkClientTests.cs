using Xunit;
using Codex.Domain.Post;
using Codex.Infrastructure.Post;

namespace Codex.Tests.Post;

public class MessageWorkClientTests
{
    private const string Claude = "https://api.anthropic.com/v1/messages";
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static MessageWorkClient Client(string text, string key = "test-key")
    {
        var handler = new FakeHttpMessageHandler();
        {
            var json = System.Text.Json.JsonSerializer.Serialize(text);
            handler.Respond(Claude, "{\"id\":\"m\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" + json + "}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}");
        }
        return new MessageWorkClient(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = key }));
    }

    [Fact]
    public async Task AMessageIsReadIntoATask()
    {
        var reading = await Client("""{"title":"Bring the folding table","day":"2026-12-26","band":"morning","minutes":15}""")
            .ReadAsync(WorkKind.Task, "Marta", "Could you bring the folding table on Saturday?", Today);

        Assert.True(reading.Read);
        Assert.Equal("Bring the folding table", reading.Title);
        Assert.Equal(new DateOnly(2026, 12, 26), reading.Day);
    }

    [Fact]
    public async Task NoKeyStillOpensTheReadBackWithTheMessagesWords()
    {
        var reading = await Client("ignored", key: "").ReadAsync(WorkKind.Task, "Marta", "Bring the table", Today);

        Assert.False(reading.Read);
        Assert.Equal("Bring the table", reading.Title);
    }

    [Fact]
    public async Task AFailedCallStillOpensTheReadBack()
    {
        var lines = new List<string>();
        var handler = new FakeHttpMessageHandler();
        handler.RespondSequence(Claude, ("{}", System.Net.HttpStatusCode.ServiceUnavailable));
        var client = new MessageWorkClient(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = "k" }), log: lines.Add);

        var reading = await client.ReadAsync(WorkKind.Event, "Owen", "Dinner Thursday at 7?", Today);

        Assert.False(reading.Read);
        Assert.Equal(WorkKind.Event, reading.Kind);
        Assert.Single(lines);
    }
}
