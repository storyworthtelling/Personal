using Xunit;
using Codex.Domain.Post;
using Codex.Infrastructure.Post;

namespace Codex.Tests.Post;

public class FoundAskClientTests
{
    private const string Claude = "https://api.anthropic.com/v1/messages";
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static FoundAskClient Client(string text)
    {
        var handler = new FakeHttpMessageHandler();
        var json = System.Text.Json.JsonSerializer.Serialize(text);
        handler.Respond(Claude, "{\"id\":\"m\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" + json + "}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}");
        return new FoundAskClient(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = "k" }));
    }

    [Fact]
    public async Task AnAskIsFound()
    {
        var (read, ask) = await Client("""{"ask":"task","quote":"Could you bring the table?","title":"Bring the table"}""")
            .ReadAsync("Marta", "Could you bring the table?", Today, mailOnly: false);

        Assert.True(read);
        Assert.Equal("Bring the table", ask!.Work.Title);
    }

    [Fact]
    public async Task NothingAskedIsReadAndHoldsNothing()
    {
        var (read, ask) = await Client("""{"ask":"none"}""").ReadAsync("Marta", "Are you home?", Today, mailOnly: false);

        Assert.True(read);
        Assert.Null(ask);
    }

    [Fact]
    public async Task AFailedCallIsNotReadSoItIsTriedAgain()
    {
        var lines = new List<string>();
        var handler = new FakeHttpMessageHandler();
        handler.RespondSequence(Claude, ("{}", System.Net.HttpStatusCode.ServiceUnavailable));
        var client = new FoundAskClient(new HttpClient(handler),
            Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = "k" }), log: lines.Add);

        var (read, ask) = await client.ReadAsync("Owen", "Dinner Thursday at 7?", Today, mailOnly: false);

        Assert.False(read);
        Assert.Null(ask);
        Assert.Single(lines);
    }
}
