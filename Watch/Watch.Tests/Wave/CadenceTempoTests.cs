using Watch.Domain.Wave;
using Watch.Tests.Guard;

namespace Watch.Tests.Wave;

/// <summary>
/// Cadence tempo (P14 C5, W-6.1.9, A21, A84, A85): walking and running set the beat. A move of 5% or less stretches the track
/// playing, its pitch kept; a bigger one fades to a queued track near the new tempo, chosen as Score's Workout chooses; and a
/// tempo moves only once the new cadence has held for a while, and not again straight after, so it doesn't hunt.
/// </summary>
public class CadenceTempoTests
{
    private const string Playing = "t0123456789abcdef";
    private const string Slow = "t1111111111111111";
    private const string Half = "t2222222222222222";
    private const string Quick = "t3333333333333333";

    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 7, 0, 0, TimeSpan.Zero);
    private static readonly string ScoresPool = Path.Combine(WatchFiles.RepoRoot(), "FocusPhone", "Codex.Domain", "Music", "TempoPool.cs");

    private static DateTimeOffset At(int second) => T0.AddSeconds(second);

    // One reading a second, from the second given, for as many seconds; the steps that weren't holds.
    private static List<(int Second, TempoStep Step)> Feed(
        CadenceTempo tempo, int? stepsPerMinute, int from, int seconds, TempoTrack? playing, IReadOnlyList<TempoTrack> queued) =>
        Varying(tempo, _ => stepsPerMinute, from, seconds, playing, queued);

    private static List<(int Second, TempoStep Step)> Varying(
        CadenceTempo tempo, Func<int, int?> cadence, int from, int seconds, TempoTrack? playing, IReadOnlyList<TempoTrack> queued)
    {
        var moved = new List<(int, TempoStep)>();
        for (var second = from; second < from + seconds; second++)
        {
            var step = tempo.Heard(cadence(second), playing, queued, At(second));
            if (step.Move != TempoMove.Hold)
            {
                moved.Add((second, step));
            }
        }
        return moved;
    }

    // A tempo settled on 110 beats a minute over a track of 110, at second 10.
    private static CadenceTempo SettledAt110(TempoTrack playing)
    {
        var tempo = new CadenceTempo();
        Feed(tempo, 110, 0, 11, playing, []);
        Assert.Equal(110, tempo.Target);
        return tempo;
    }

    [Fact]
    public void TheRulesAreTheOnesChosen()
    {
        Assert.Equal(50, CadenceTempo.MostStretch);
        Assert.Equal(3, CadenceTempo.Band);
        Assert.Equal(TimeSpan.FromSeconds(10), CadenceTempo.Settle);
        Assert.Equal(TimeSpan.FromSeconds(20), CadenceTempo.Gap);
    }

    [Fact]
    public void TheDialIsScores()
    {
        var pool = File.ReadAllText(ScoresPool);

        Assert.Contains($"public const int Slowest = {CadenceTempo.Slowest};", pool, StringComparison.Ordinal);
        Assert.Contains($"public const int Fastest = {CadenceTempo.Fastest};", pool, StringComparison.Ordinal);
    }

    [Fact]
    public void StandingStillHolds()
    {
        var tempo = new CadenceTempo();

        Assert.Empty(Feed(tempo, 0, 0, 30, new TempoTrack(Playing, 110), []));
        Assert.Empty(Feed(tempo, null, 30, 30, new TempoTrack(Playing, 110), []));
        Assert.Null(tempo.Target);
        Assert.Equal(1000, tempo.Rate);
    }

    [Fact]
    public void TheFirstTempoWaitsToSettle()
    {
        var tempo = new CadenceTempo();

        var moved = Feed(tempo, 110, 0, 30, new TempoTrack(Playing, 112), []);

        var (second, step) = Assert.Single(moved);
        Assert.Equal(10, second);
        Assert.Equal(new TempoStep(TempoMove.Stretch, 982, null), step);
        Assert.Equal(110, tempo.Target);
        Assert.Equal(982, tempo.Rate);
    }

    [Theory]
    [InlineData(190, 180)]
    [InlineData(70, 90)]
    public void TheTempoStaysOnScoresDial(int cadence, int target)
    {
        var tempo = new CadenceTempo();

        Feed(tempo, cadence, 0, 11, null, []);

        Assert.Equal(target, tempo.Target);
    }

    [Fact]
    public void ASmallMoveStretches()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        var moved = Feed(tempo, 114, 11, 40, new TempoTrack(Playing, 110), []);

        var (_, step) = Assert.Single(moved);
        Assert.Equal(new TempoStep(TempoMove.Stretch, 1036, null), step);
    }

    [Fact]
    public void ABigMoveFadesToAQueuedTrackNearTheTempo()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));
        TempoTrack[] queued = [new(Slow, 120), new(Half, 80), new(Quick, 0)];

        var moved = Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), queued);

        var (_, step) = Assert.Single(moved);
        Assert.Equal(new TempoStep(TempoMove.Crossfade, 1000, Half), step);
        Assert.Equal(160, tempo.Target);
    }

    [Fact]
    public void TheTrackFadedToIsStretchedTheRestOfTheWay()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        var moved = Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), [new(Quick, 156)]);

        Assert.Equal(new TempoStep(TempoMove.Crossfade, 1026, Quick), Assert.Single(moved).Step);
    }

    [Fact]
    public void AFadeThatDidntHappenStretchesWhatPlays()
    {
        // Fix round, finding 11: the queue refused the track or the player had nowhere to go, so the track faded from plays on;
        // it is stretched toward the tempo as far as 5%, and the rate kept is the one asked of the player.
        var tempo = SettledAt110(new TempoTrack(Playing, 110));
        Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), [new(Quick, 156)]);

        var step = tempo.Unfaded(new TempoTrack(Playing, 110));

        Assert.Equal(new TempoStep(TempoMove.Stretch, 1050, null), step);
        Assert.Equal(1050, tempo.Rate);
        Assert.Equal(TempoMove.Hold, tempo.Arrived(new TempoTrack(Playing, 110)).Move);
    }

    [Fact]
    public void AFadeThatDidntHappenIsAlwaysApplied()
    {
        // The crossfade's rate was never applied, so even a rate equal to it is asked of the player again.
        var tempo = SettledAt110(new TempoTrack(Playing, 110));
        Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), [new(Half, 80)]);

        Assert.Equal(new TempoStep(TempoMove.Stretch, PlaybackRate.Recorded, null), tempo.Unfaded(new TempoTrack(Playing, 0)));
        Assert.Equal(TempoStep.Hold, tempo.Unfaded(null));
    }

    [Fact]
    public void ABigMoveWithNothingNearStretchesAsFarAsFivePercent()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        var moved = Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), [new(Slow, 120)]);

        Assert.Equal(new TempoStep(TempoMove.Stretch, 1050, null), Assert.Single(moved).Step);
    }

    [Fact]
    public void AnUnmeasuredTrackWithNothingNearHolds()
    {
        var tempo = new CadenceTempo();

        Assert.Empty(Feed(tempo, 150, 0, 40, new TempoTrack(Playing, 0), [new(Slow, 120)]));
        Assert.Equal(150, tempo.Target);
        Assert.Equal(1000, tempo.Rate);
    }

    [Fact]
    public void AnUnmeasuredTrackFadesWhenOneIsNear()
    {
        var tempo = new CadenceTempo();

        var moved = Feed(tempo, 150, 0, 40, new TempoTrack(Playing, 0), [new(Quick, 150)]);

        Assert.Equal(new TempoStep(TempoMove.Crossfade, 1000, Quick), Assert.Single(moved).Step);
    }

    [Fact]
    public void ThePlayingTrackIsNeverItsOwnMatch()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        var moved = Feed(tempo, 160, 11, 40, new TempoTrack(Playing, 110), [new(Playing, 160)]);

        Assert.Equal(TempoMove.Stretch, Assert.Single(moved).Step.Move);
    }

    [Fact]
    public void ItDoesNotHunt()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));
        int[] wobble = [107, 113, 108, 112, 110, 113, 107];

        Assert.Empty(Varying(tempo, second => wobble[second % wobble.Length], 11, 120, new TempoTrack(Playing, 110), [new(Half, 80)]));
        Assert.Equal(110, tempo.Target);
    }

    [Fact]
    public void ABriefChangeIsLetPass()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        Assert.Empty(Varying(tempo, second => second < 40 ? 150 : 110, 31, 60, new TempoTrack(Playing, 110), [new(Half, 75)]));
    }

    [Fact]
    public void ChangesAreSpacedApart()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 110));

        var moved = Feed(tempo, 125, 11, 40, new TempoTrack(Playing, 120), []);

        // Settled at second 21, but the last change was at second 10: the next waits for second 30.
        Assert.Equal(30, Assert.Single(moved).Second);
    }

    [Fact]
    public void StandingStillKeepsTheTempo()
    {
        var tempo = SettledAt110(new TempoTrack(Playing, 104));
        var rate = tempo.Rate;

        Assert.Empty(Feed(tempo, 0, 11, 60, new TempoTrack(Playing, 104), [new(Half, 70)]));
        Assert.Equal(110, tempo.Target);
        Assert.Equal(rate, tempo.Rate);
    }

    [Fact]
    public void NothingPlayingHoldsButKeepsTheTempo()
    {
        var tempo = new CadenceTempo();

        Assert.Empty(Feed(tempo, 130, 0, 30, null, [new(Quick, 130)]));
        Assert.Equal(130, tempo.Target);
    }

    [Fact]
    public void BeforeATempoANewTrackPlaysAsRecorded()
    {
        var tempo = new CadenceTempo();

        Assert.Equal(TempoStep.Hold, tempo.Arrived(new TempoTrack(Slow, 100)));
        Assert.Equal(1000, tempo.Rate);
    }

    [Fact]
    public void ANewTrackIsStretchedAsFarAsFivePercent()
    {
        var tempo = new CadenceTempo();
        Feed(tempo, 120, 0, 11, null, []);

        Assert.Equal(new TempoStep(TempoMove.Stretch, 1050, null), tempo.Arrived(new TempoTrack(Slow, 100)));
        Assert.Equal(new TempoStep(TempoMove.Stretch, 1017, null), tempo.Arrived(new TempoTrack(Quick, 118)));
        Assert.Equal(new TempoStep(TempoMove.Stretch, 1000, null), tempo.Arrived(new TempoTrack(Half, 0)));
        Assert.Equal(TempoStep.Hold, tempo.Arrived(null));
    }

    [Fact]
    public void OffGoesBackToAsRecorded()
    {
        var tempo = new CadenceTempo();
        Feed(tempo, 120, 0, 11, new TempoTrack(Playing, 115), []);
        Assert.NotEqual(1000, tempo.Rate);

        Assert.Equal(new TempoStep(TempoMove.Stretch, 1000, null), tempo.Off());
        Assert.Null(tempo.Target);
        Assert.Equal(TempoStep.Hold, tempo.Off());
    }
}
