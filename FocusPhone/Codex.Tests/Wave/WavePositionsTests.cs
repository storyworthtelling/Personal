using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// The phone's end of the position reports (A20, P14 C2): what Score's player holds, as the wire carries it, as one more of
/// the run of reports, and the wrist's newest report held with when the phone heard it.
/// </summary>
public class WavePositionsTests
{
    private static readonly PlayerState Playing = new(FieldNotesFile, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(222), true, 1.0f, 60);

    [Fact]
    public void NothingLoadedIsNothingPlaying()
    {
        Assert.Null(WavePositions.Now(null, Library()));
        Assert.Null(WavePositions.Now(Playing with { MediaId = null }, Library()));
    }

    [Fact]
    public void ThePhonesPlayerIsReported()
    {
        var now = WavePositions.Now(new PlayerState("lf-42", TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(52), false, 1.5f, 40), Library());

        Assert.Equal(new NowPlaying(WaveSide.Phone, WaveMedium.Podcast, WaveIds.Episode("lf-42"), TimeSpan.FromMinutes(20), false, 1500, 40), now);
    }

    [Fact]
    public void AnItemTheWristCannotHoldIsNothing()
    {
        // An audition of a track the owner never saved: playing, but not in the library the wrist has.
        Assert.Null(WavePositions.Now(Playing with { MediaId = "tidal:55555" }, Library()));
    }

    [Theory]
    [InlineData(4.0f, 3000)]
    [InlineData(0.25f, 500)]
    [InlineData(1.2f, 1200)]
    [InlineData(1.0f, 1000)]
    public void TheSpeedIsThousandthsWithinTheWire(float speed, int rate)
    {
        Assert.Equal(rate, WavePositions.Now(Playing with { Speed = speed }, Library())!.Rate);
    }

    [Theory]
    [InlineData(120, 100)]
    [InlineData(-3, 0)]
    [InlineData(55, 55)]
    public void TheVolumeIsWithinTheWire(int volume, int expected)
    {
        Assert.Equal(expected, WavePositions.Now(Playing with { Volume = volume }, Library())!.Volume);
    }

    [Fact]
    public void APositionIsWithinTheWire()
    {
        Assert.Equal(TimeSpan.Zero, WavePositions.Now(Playing with { Position = TimeSpan.FromSeconds(-1) }, Library())!.Position);
        Assert.Equal(WaveLimits.Length, WavePositions.Now(Playing with { Position = TimeSpan.FromHours(30) }, Library())!.Position);
    }

    [Fact]
    public void EachReportIsOnePastTheLast()
    {
        var book = new PositionBook();

        var first = book.Report(Playing, Library(), T0);
        var second = book.Report(null, Library(), T0.AddSeconds(5));

        Assert.Equal(1, first.Seq);
        Assert.Equal(T0, first.At);
        Assert.Equal(WaveSide.Phone, first.Now!.Player);
        Assert.Equal(new WavePosition(null, 2, T0.AddSeconds(5)), second);
        Assert.Equal(second, book.Held);
        Assert.Equal(T0.AddSeconds(5), book.HeldAt);
    }

    [Fact]
    public void ANewerWristReportIsHeldAndTheNextReportFollowsIt()
    {
        var book = new PositionBook();
        book.Report(Playing, Library(), T0);
        var wrist = new WavePosition(new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(LowTideFile), TimeSpan.FromSeconds(60), true, 1000, 30), 7, T0);

        Assert.True(book.Heard(wrist, T0.AddSeconds(2)));

        Assert.Equal(wrist, book.Held);
        Assert.Equal(T0.AddSeconds(2), book.HeldAt);
        Assert.Equal(8, book.Report(null, Library(), T0.AddSeconds(3)).Seq);
    }

    [Fact]
    public void AnOlderWristReportIsLetGo()
    {
        var book = new PositionBook();
        book.Heard(new WavePosition(null, 9, T0), T0);

        Assert.False(book.Heard(new WavePosition(null, 4, T0.AddSeconds(1)), T0.AddSeconds(1)));
        Assert.Equal(9, book.Held!.Seq);
    }

    [Fact]
    public void TheWristIsWhatItLastSaidItPlays()
    {
        var book = new PositionBook();
        var now = new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(LowTideFile), TimeSpan.FromSeconds(60), true, 1000, 30);
        book.Heard(new WavePosition(now, 3, T0), T0);

        Assert.Equal((now, TimeSpan.FromSeconds(12)), book.Wrist(T0.AddSeconds(12)));

        book.Report(Playing, Library(), T0.AddSeconds(13));
        Assert.Null(book.Wrist(T0.AddSeconds(14)));
    }

    [Fact]
    public void NothingHeardIsNoWrist()
    {
        Assert.Null(new PositionBook().Wrist(T0));
        Assert.Null(new PositionBook().Held);
    }
}
