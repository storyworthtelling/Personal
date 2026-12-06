using System.Text;
using Constitution.Infrastructure.Beat;
using Watch.Domain;
using Watch.Domain.Beat.Logs;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Constitution.Tests.Beat;

/// <summary>
/// Release D fix round, part 2: Constitution's end of Beat's log relay, on Wave's pattern. A batch of the wrist's lines is read
/// on <see cref="WatchIdentity.BeatLogPath"/> as strictly as every Beat contract, capped, and every line checked again here: a line
/// shaped like an address, a host, a token or a long id is dropped as Score drops it, and so is any line that could carry a
/// Body reading (a number of two digits or more that is not a version, a decimal, a time, or a reading's unit). What is kept is
/// written into Constitution's own log under <c>LogSources.Beat</c>, so it rides the outbox to the weekly loop.
/// </summary>
public class BeatLogIntakeTests
{
    private static readonly DateTimeOffset At = new(2026, 3, 14, 7, 30, 0, TimeSpan.Zero);

    private const string Id = "beat-0123456789abcdef0123456789abcdef";

    private static byte[] Encode(int dropped, params string[] lines) =>
        BeatLogCodec.Encode(new WristLogBatch(Id, dropped, lines.Select((text, at) => new WristLine(WristLevel.Info, At.AddSeconds(at), text)).ToList()));

    [Fact]
    public void BeatsOwnLinesAreKept()
    {
        var taken = BeatLogIntake.Take(Encode(
            3,
            "BEAT wrist: QuietHeld",
            "BEAT wrist: HeldOnWatch 2",
            "CONTRACT beat/session: received v1",
            "BEAT health: MetricUnsupported 1",
            "BEAT a held session wouldn’t open: Java.Security.KeyStoreException"));

        Assert.Equal(ContractRefusal.None, taken.Refusal);
        Assert.Equal(5, taken.Lines.Count);
        Assert.Equal(3, taken.DroppedOnWrist);
        Assert.Equal(0, taken.Refused);
    }

    [Theory]
    [InlineData("BEAT heart 142")]
    [InlineData("BEAT wrist: TempoSent 312")]
    [InlineData("BEAT ran 5.2 km")]
    [InlineData("BEAT pace 5:41")]
    [InlineData("BEAT 88 bpm")]
    [InlineData("BEAT 3 bpm")]
    [InlineData("BEAT cadence of 9 spm")]
    [InlineData("BEAT distance 400 metres")]
    [InlineData("BEAT 1,200 meters")]
    [InlineData("BEAT zone 4")]
    public void ALineThatCouldCarryAReadingIsDroppedAndCounted(string text)
    {
        var taken = BeatLogIntake.Take(Encode(0, "BEAT wrist: QuietHeld", text));

        Assert.Equal(["BEAT wrist: QuietHeld"], taken.Lines.Select(line => line.Text));
        Assert.Equal(1, taken.Refused);
    }

    [Theory]
    [InlineData("BEAT fetching https://example.com/a stopped")]
    [InlineData("BEAT header Bearer invented")]
    [InlineData("BEAT the host was www.example.com")]
    [InlineData("BEAT cdn.example.net refused")]
    public void ALineCarryingAnAddressOrATokenIsDroppedAsScoreDropsIt(string text)
    {
        var taken = BeatLogIntake.Take(Encode(0, text));

        Assert.Empty(taken.Lines);
        Assert.Equal(1, taken.Refused);
    }

    [Fact]
    public void AnIdIsDropped()
    {
        // A session's own id is 37 characters: never a log's.
        var taken = BeatLogIntake.Take(Encode(0, "BEAT kept " + Id));

        Assert.Empty(taken.Lines);
        Assert.Equal(1, taken.Refused);
    }

    [Fact]
    public void ABatchOnAnotherPathOrNewerIsRefusedWhole()
    {
        Assert.Equal(ContractRefusal.Newer, BeatLogIntake.Take(Encoding.UTF8.GetBytes("""{"v":9,"kind":"lines"}""")).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, BeatLogIntake.Take(Encoding.UTF8.GetBytes("""{"v":1,"kind":"lines","id":"beat-1"}""")).Refusal);
        Assert.Equal(ContractRefusal.Unreadable, BeatLogIntake.Take(null).Refusal);
    }

    [Fact]
    public void AKeptLineIsWrittenAsTheWristsOwn()
    {
        var line = new WristLine(WristLevel.Info, At, "BEAT wrist: QuietHeld");

        Assert.Equal("WRIST 2026-03-14T07:30:00.000+00:00 BEAT wrist: QuietHeld", BeatLogIntake.Line(line));
        Assert.Equal("BEAT log lines from the wrist: 2 dropped on the wrist, 1 refused here", BeatLogIntake.Lost(2, 1));
        Assert.Equal("BEAT log lines from the wrist refused: Newer", BeatLogIntake.Refused(ContractRefusal.Newer));
    }

    [Fact]
    public void TheWristLineCarriesNoBodyOnItsOwnStamp()
    {
        // The stamp is the wrist's own time and is written by the intake, not read for a reading: it is never checked as one.
        var line = new WristLine(WristLevel.Info, At.AddMinutes(42), "BEAT wrist: QuietHeld");

        Assert.False(BeatLogIntake.CarriesBody(line.Text));
        Assert.StartsWith("WRIST 2026-03-14T08:12:00", BeatLogIntake.Line(line), StringComparison.Ordinal);
    }
}
