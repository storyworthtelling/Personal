using System.Text;
using Watch.Domain;
using Watch.Domain.Beat.Logs;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Watch.Tests.Beat.Logs;

/// <summary>
/// Release D fix round, part 2: Beat's own log lines, batched and told to Constitution on <see cref="WatchIdentity.BeatLogPath"/>,
/// so the weekly log loop sees the watch, as Wave's are told to Score. The same wire as Wave's relay, read on Beat's path only,
/// named by an id the wrist chose, and as strict: a newer <c>v</c> first, then any missing, extra or malformed field refuses
/// the whole batch. The path is kept apart from the Beat paths, which carry the plan and the Body record.
/// </summary>
public class BeatLogCodecTests
{
    private static readonly DateTimeOffset At = new(2026, 3, 14, 7, 30, 0, TimeSpan.Zero);

    private static readonly WristLogBatch Batch = new("beat-0123456789abcdef0123456789abcdef", 2,
    [
        new WristLine(WristLevel.Info, At, "BEAT wrist: QuietHeld"),
        new WristLine(WristLevel.Warn, At.AddSeconds(3), "CONTRACT beat/session: not sent, TimeoutException"),
    ]);

    [Fact]
    public void ThePathIsFrozenAndKeptApartFromTheBeatPaths()
    {
        Assert.Equal("/beat/log", WatchIdentity.BeatLogPath);
        Assert.DoesNotContain(WatchIdentity.BeatLogPath, WatchIdentity.BeatPaths);
    }

    [Fact]
    public void ABatchRoundTrips()
    {
        var read = BeatLogCodec.Decode(WatchIdentity.BeatLogPath, BeatLogCodec.Encode(Batch));

        Assert.Equal(ContractRefusal.None, read.Refusal);
        Assert.Equal(Batch.Id, read.Message!.Id);
        Assert.Equal(Batch.Dropped, read.Message.Dropped);
        Assert.Equal(Batch.Lines, read.Message.Lines);
    }

    [Fact]
    public void ItIsReadOnItsOwnPathOnly()
    {
        var bytes = BeatLogCodec.Encode(Batch);

        Assert.Equal(ContractRefusal.Unreadable, BeatLogCodec.Decode(WatchIdentity.BeatSessionPath, bytes).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, BeatLogCodec.Decode(WatchIdentity.WaveLogPath, bytes).Refusal);
    }

    [Fact]
    public void ABatchIsNamedByTheWrist()
    {
        var bytes = BeatLogCodec.Encode(Batch with { Id = "Not An Id" });

        Assert.Equal(ContractRefusal.Unreadable, BeatLogCodec.Decode(WatchIdentity.BeatLogPath, bytes).Refusal);
    }

    [Fact]
    public void ANewerVersionIsRefusedFirst()
    {
        var read = BeatLogCodec.Decode(WatchIdentity.BeatLogPath, Encoding.UTF8.GetBytes("""{"v":2,"kind":"lines","what":"anything"}"""));

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
    }

    [Theory]
    [InlineData("""{"v":1,"kind":"lines","id":"beat-1","dropped":0,"lines":[],"extra":1}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"beat-1","lines":[]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"beat-1","dropped":-1,"lines":[]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"beat-1","dropped":0,"lines":[{"level":"loud","at":1,"text":"BEAT"}]}""")]
    [InlineData("not json")]
    public void AnythingMalformedIsRefusedWhole(string json)
    {
        Assert.Equal(ContractRefusal.Unreadable, BeatLogCodec.Decode(WatchIdentity.BeatLogPath, Encoding.UTF8.GetBytes(json)).Refusal);
    }
}
