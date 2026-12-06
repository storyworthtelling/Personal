using Watch.Domain.Beat;
using Watch.Domain.Wave;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// What Beat tells Wave the tempo is (P14 D4, W-7.1.6, PC3, A21, A85). On foot, the steps a minute, which win over the plan;
/// before the steps are in, the plan's band. Strength, a ride and a row play to the plan's band, since Health Services offers
/// no pedalling or stroke rate. A band is told as its middle, inside Score's dial. Nothing is told before Start, after the end,
/// or for an exercise with no band and no steps. And it is told every few seconds, not every reading.
/// </summary>
public class BeatTempoTests
{
    private static readonly BeatExercise Banded = new("Easy run", 1, 0, TimeSpan.FromMinutes(30), TimeSpan.Zero, 160, 170);

    private static readonly BeatExercise Unbanded = new("Easy run", 1, 0, TimeSpan.FromMinutes(30), TimeSpan.Zero, 0, 0);

    private static BeatWorkout Of(BeatKind kind, params BeatExercise[] exercises) => new(RunId, kind, TimeSpan.FromMinutes(30), 2, null, exercises);

    private static SessionRun Started(BeatWorkout workout)
    {
        var run = new SessionRun(workout);
        run.Start(T0);
        return run;
    }

    [Theory]
    [InlineData(BeatKind.Run)]
    [InlineData(BeatKind.Walk)]
    [InlineData(BeatKind.Treadmill)]
    public void OnFootTheStepsAreTheBeat(BeatKind kind)
    {
        var workout = Of(kind, Banded);

        Assert.Equal(172, BeatTempo.For(workout, Started(workout), 172));
        Assert.Equal(0, BeatTempo.For(workout, Started(workout), 0));
    }

    [Fact]
    public void OnFootBeforeTheStepsAreInThePlansBandIsTheBeat()
    {
        var workout = Of(BeatKind.Run, Banded);

        Assert.Equal(165, BeatTempo.For(workout, Started(workout), null));
    }

    [Fact]
    public void OnFootWithNoStepsAndNoBandThereIsNothingToTell()
    {
        var workout = Of(BeatKind.Run, Unbanded);

        Assert.Null(BeatTempo.For(workout, Started(workout), null));
    }

    [Theory]
    [InlineData(BeatKind.Strength)]
    [InlineData(BeatKind.Cycle)]
    [InlineData(BeatKind.Row)]
    [InlineData(BeatKind.Mobility)]
    public void ElsewhereThePlansBandIsTheBeat(BeatKind kind)
    {
        var workout = Of(kind, Banded);

        // A cadence a ride or a row might one day carry is not counted as steps.
        Assert.Equal(165, BeatTempo.For(workout, Started(workout), 80));
    }

    [Fact]
    public void StrengthFollowsTheExerciseInHand()
    {
        // The fixture's squat carries 100–120, the push-up none.
        var run = Started(Strength);
        Assert.Equal(110, BeatTempo.For(Strength, run, null));

        for (var tap = 0; tap < 3; tap++)
        {
            run.Tap(T0.AddMinutes(tap + 1));
            run.Tap(T0.AddMinutes(tap + 1).AddSeconds(10));
        }

        Assert.Equal(1, run.Exercise);
        Assert.Null(BeatTempo.For(Strength, run, null));
    }

    [Theory]
    [InlineData(40, 50, CadenceTempo.Slowest)]
    [InlineData(200, 240, CadenceTempo.Fastest)]
    [InlineData(121, 124, 123)]
    public void ABandIsToldInsideScoresDial(int low, int high, int told)
    {
        var workout = Of(BeatKind.Strength, new BeatExercise("Lunge", 2, 10, TimeSpan.Zero, TimeSpan.Zero, low, high));

        Assert.Equal(told, BeatTempo.For(workout, Started(workout), null));
    }

    [Fact]
    public void NothingIsToldBeforeStartOrAfterTheEnd()
    {
        var workout = Of(BeatKind.Run, Banded);
        var run = new SessionRun(workout);
        Assert.Null(BeatTempo.For(workout, run, 170));

        run.Start(T0);
        run.Stop(T0.AddMinutes(5));
        Assert.Null(BeatTempo.For(workout, run, 170));
    }

    [Fact]
    public void TheFirstBeatIsToldAtOnce()
    {
        var pace = new TempoPace();

        Assert.True(pace.Due(165, TimeSpan.Zero));
    }

    [Fact]
    public void TheSameBeatIsToldAgainOnlyAfterTheResend()
    {
        var pace = new TempoPace();
        Assert.True(pace.Due(165, TimeSpan.Zero));

        Assert.False(pace.Due(165, TempoPace.Resend - TimeSpan.FromMilliseconds(1)));
        Assert.True(pace.Due(165, TempoPace.Resend));
    }

    [Fact]
    public void AChangedBeatIsToldSoonButNotAtEveryReading()
    {
        var pace = new TempoPace();
        Assert.True(pace.Due(165, TimeSpan.Zero));

        Assert.False(pace.Due(170, TempoPace.Least - TimeSpan.FromMilliseconds(1)));
        Assert.True(pace.Due(170, TempoPace.Least));
    }

    [Fact]
    public void ThePaceIsTheDecidedOne()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), TempoPace.Least);
        Assert.Equal(TimeSpan.FromSeconds(5), TempoPace.Resend);
        Assert.True(TempoPace.Resend * 3 <= TempoLead.Fresh);
    }
}
