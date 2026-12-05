using System.Text;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Watch.Tests.Wave.Logs;

/// <summary>
/// The wrist's log relay (P14 C4, the owner's request): Wave's own log lines, batched, sent to Score on
/// <see cref="WatchIdentity.WaveLogPath"/>, so the weekly log loop sees what happens on the watch. As strict as every Wave
/// contract: a newer <c>v</c> is refused first, and a missing, extra or malformed field refuses the whole batch.
/// </summary>
public class WristLogCodecTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 30, 0, TimeSpan.Zero);

    private static readonly WristLogBatch Batch = new("w-0123456789abcdef", 3,
    [
        new WristLine(WristLevel.Info, At, "KEYS route Watch: None (seen 1)"),
        new WristLine(WristLevel.Warn, At.AddSeconds(4), "WAVE the player stopped on an error"),
    ]);

    [Fact]
    public void ABatchRoundTrips()
    {
        var read = WristLogCodec.Decode(WatchIdentity.WaveLogPath, WristLogCodec.Encode(Batch));

        Assert.Equal(ContractRefusal.None, read.Refusal);
        Assert.Equal(Batch.Id, read.Message!.Id);
        Assert.Equal(Batch.Dropped, read.Message.Dropped);
        Assert.Equal(Batch.Lines, read.Message.Lines);
        Assert.Equal(WatchIdentity.WaveLogPath, Batch.Path);
    }

    [Fact]
    public void ItIsReadOnItsOwnPathOnly()
    {
        var bytes = WristLogCodec.Encode(Batch);

        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveQueuePath, bytes).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveSourcePath, bytes).Refusal);
    }

    [Fact]
    public void ANewerVersionIsRefusedFirst()
    {
        var read = Decode("""{"v":2,"kind":"lines","what":"anything"}""");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
    }

    [Theory]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[],"extra":1}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","lines":[]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"W 1","dropped":0,"lines":[]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":-1,"lines":[]}""")]
    [InlineData("""{"v":1,"kind":"other","id":"w-1","dropped":0,"lines":[]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"loud","at":1,"text":"a"}]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":-1,"text":"a"}]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":1,"text":""}]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":1,"text":"a\nb"}]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":1}]}""")]
    [InlineData("""{"v":1,"kind":"lines","id":"w-1","dropped":0,"lines":[{"level":"info","at":1,"text":"a","more":1}]}""")]
    [InlineData("""{"kind":"lines","id":"w-1","dropped":0,"lines":[]}""")]
    [InlineData("not json")]
    public void AnythingMalformedIsRefused(string json)
    {
        Assert.Equal(ContractRefusal.Unreadable, Decode(json).Refusal);
    }

    [Fact]
    public void TooManyLinesAreRefused()
    {
        var lines = Enumerable.Range(0, WristLogLimits.BatchLines + 1).Select(_ => new WristLine(WristLevel.Info, At, "a")).ToList();

        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveLogPath, WristLogCodec.Encode(Batch with { Lines = lines })).Refusal);
    }

    [Fact]
    public void ALineTooLongIsRefused()
    {
        var line = new WristLine(WristLevel.Info, At, new string('a', WristLogLimits.LineChars + 1));

        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveLogPath, WristLogCodec.Encode(Batch with { Lines = [line] })).Refusal);
    }

    [Fact]
    public void NothingAndTooMuchAreRefused()
    {
        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveLogPath, null).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveLogPath, []).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, WristLogCodec.Decode(WatchIdentity.WaveLogPath, new byte[WristLogCodec.MaxBytes + 1]).Refusal);
    }

    [Fact]
    public void AFullBatchFitsAMessage()
    {
        // The worst the ring can hand over: every line as long as a line may be, each character one that JSON escapes.
        var text = new string('"', WristLogLimits.LineChars);
        var lines = Enumerable.Range(0, WristLogLimits.BatchBytes / Encoding.UTF8.GetByteCount(text)).Select(_ => new WristLine(WristLevel.Warn, At, text)).ToList();

        Assert.True(WristLogCodec.Encode(Batch with { Lines = lines }).Length <= WristLogCodec.MaxBytes);
    }

    private static ContractRead<WristLogBatch> Decode(string json) => WristLogCodec.Decode(WatchIdentity.WaveLogPath, Encoding.UTF8.GetBytes(json));
}
