using Xunit;
using Codex.Domain.Post;

namespace Codex.Tests.Post;

public class FlyerTests
{
    private static readonly DateOnly Sent = new(2026, 3, 2);
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AReadableFlyerGivesItsEvents()
    {
        var reply = "{\"events\":[{\"title\":\"Spring concert\",\"startsOn\":\"2026-03-14\",\"startsAt\":\"18:30\",\"location\":\"Juniper Hall\",\"confidence\":\"high\"}],\"unclear\":null}";
        var reading = FlyerReading.Parse(reply, Sent);
        Assert.Single(reading.Events);
        Assert.Null(reading.Unclear);
        Assert.False(reading.CallFailed);
    }

    [Fact]
    public void AnOccasionWithoutADateIsKeptAsWhatToAskAbout()
    {
        var reply = "{\"events\":[],\"unclear\":\"Bake sale, the date is smudged\"}";
        var reading = FlyerReading.Parse(reply, Sent);
        Assert.Empty(reading.Events);
        Assert.Equal("Bake sale, the date is smudged", reading.Unclear);
    }

    [Fact]
    public void AGarbledReplyIsNotARead()
    {
        var reading = FlyerReading.Parse("sorry, no", Sent);
        Assert.Empty(reading.Events);
        Assert.Null(reading.Unclear);
        Assert.True(reading.CallFailed);
    }

    [Fact]
    public void ALongUnclearNoteIsCutShort()
    {
        var reply = "{\"events\":[],\"unclear\":\"" + new string('x', 400) + "\"}";
        Assert.True(FlyerReading.Parse(reply, Sent).Unclear!.Length <= FlyerReading.MaxUnclear);
    }

    [Fact]
    public void AQueuedFlyerIsUnreadUntilItIsReadOrGivenUp()
    {
        var queue = FlyerQueue.Empty.Add("a", Now);
        Assert.Single(queue.Unread);
        Assert.Empty(queue.Asks);
        queue = queue.Failed("a").Failed("a");
        Assert.Single(queue.Unread);
        queue = queue.Failed("a");
        Assert.Empty(queue.Unread);
        Assert.Single(queue.Asks);
    }

    [Fact]
    public void ANoteTurnsAFlyerIntoAnAsk()
    {
        var queue = FlyerQueue.Empty.Add("a", Now).Unclear("a", "Bake sale");
        Assert.Empty(queue.Unread);
        Assert.Equal("Bake sale", queue.Asks.Single().Note);
    }

    [Fact]
    public void ADoneFlyerIsGone()
    {
        Assert.Empty(FlyerQueue.Empty.Add("a", Now).Done("a").Flyers);
    }

    [Fact]
    public void AddingTheSameFlyerTwiceKeepsOne()
    {
        Assert.Single(FlyerQueue.Empty.Add("a", Now).Add("a", Now).Flyers);
    }

    [Fact]
    public void AFlyerIsKeptThirtyDaysThenLetGo()
    {
        var queue = FlyerQueue.Empty.Add("a", Now).Add("b", Now.AddDays(20));
        var pruned = queue.Prune(Now.AddDays(31), out var gone);
        Assert.Equal(["a"], gone);
        Assert.Equal("b", pruned.Flyers.Single().Id);
    }

    [Fact]
    public void TheQueueReadsBackFromItsText()
    {
        var queue = FlyerQueue.Empty.Add("a", Now).Unclear("a", "Bake sale").Add("b", Now);
        Assert.Equal(queue, FlyerQueueCodec.Decode(FlyerQueueCodec.Encode(queue)));
    }

    [Fact]
    public void AnUnreadableQueueIsNotAnEmptyOne()
    {
        Assert.Null(FlyerQueueCodec.Decode("{not json"));
        Assert.Equal(FlyerQueue.Empty, FlyerQueueCodec.Decode(""));
    }

    [Fact]
    public void ATypedAnswerIsHandedOnWithWhatWasUnclear()
    {
        var text = FlyerReading.AnswerText("Bake sale", "Saturday March 14 at 10am in the gym");
        Assert.Contains("Bake sale", text);
        Assert.Contains("March 14", text);
    }
}

public class FlyerQueueFileTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory().FullName;
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 12, 0, 0, TimeSpan.Zero);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    [Fact]
    public void APhotoIsKeptAndListed()
    {
        var file = new Codex.Infrastructure.Email.FlyerQueueFile(directory);
        var id = file.Add([1, 2, 3], Now);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(file.PhotoPath(id)));
        Assert.Equal(id, file.Load()!.Flyers.Single().Id);
    }

    [Fact]
    public void AnUnreadableListIsNeverWrittenOver()
    {
        var file = new Codex.Infrastructure.Email.FlyerQueueFile(directory);
        File.WriteAllText(Path.Combine(directory, "queue.json"), "{broken");
        Assert.Null(file.Load());
        Assert.Throws<InvalidOperationException>(() => file.Add([1], Now));
        Assert.Throws<InvalidOperationException>(() => file.Save(FlyerQueue.Empty));
        Assert.Equal("{broken", File.ReadAllText(Path.Combine(directory, "queue.json")));
    }

    [Fact]
    public void ADeletedPhotoIsGone()
    {
        var file = new Codex.Infrastructure.Email.FlyerQueueFile(directory);
        var id = file.Add([1], Now);
        file.DeletePhoto(id);
        Assert.False(File.Exists(file.PhotoPath(id)));
    }
}

public class FlyerReadingClientTests
{
    private const string Claude = "https://api.anthropic.com/v1/messages";

    private static Codex.Infrastructure.Email.FlyerReadingClient Client(string text, string key = "test-key")
    {
        var handler = new FakeHttpMessageHandler();
        var json = System.Text.Json.JsonSerializer.Serialize(text);
        handler.Respond(Claude, "{\"id\":\"m\",\"type\":\"message\",\"role\":\"assistant\",\"content\":[{\"type\":\"text\",\"text\":" + json + "}],\"stop_reason\":\"end_turn\",\"usage\":{\"input_tokens\":1,\"output_tokens\":1}}");
        return new Codex.Infrastructure.Email.FlyerReadingClient(
            new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new Storyworthtelling.Voice.VoiceOptions { ApiKey = key }));
    }

    [Fact]
    public async Task APhotoReadsToItsEvents()
    {
        var reading = await Client("{\"events\":[{\"title\":\"Bake sale\",\"startsOn\":\"2026-03-14\",\"confidence\":\"medium\"}],\"unclear\":null}")
            .ReadAsync("AAAA", new DateOnly(2026, 3, 2), "America/Chicago");
        Assert.Equal("Bake sale", reading.Events.Single().Title);
    }

    [Fact]
    public async Task NoKeyIsAFailedReadSoThePhotoWaits()
    {
        var reading = await Client("{}", key: "").ReadAsync("AAAA", new DateOnly(2026, 3, 2), null);
        Assert.True(reading.CallFailed);
    }
}
