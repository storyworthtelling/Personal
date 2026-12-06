using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// One session on the wrist (P14 D1): Ready until Start (A25), each set ended by a tap anywhere (A23), a rest after each with
/// its own end (O4), texts only in a rest (A26), and every set done recorded for <c>beat/session</c>. The fixture is Squat
/// 3×10 resting 45 s, Push-up 2×8 resting 30 s, then a 40 s plank with no rest.
/// </summary>
public class SessionRunTests
{
    private static DateTimeOffset After(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void ItWaitsForStart()
    {
        var run = new SessionRun(Strength);

        Assert.Equal(RunStep.Ready, run.Step);
        Assert.Null(run.Started);
        run.Tap(After(5));
        Assert.Equal(RunStep.Ready, run.Step);
        Assert.Empty(run.Done);
    }

    [Fact]
    public void StartBeginsTheFirstSet()
    {
        var run = new SessionRun(Strength);

        run.Start(T0);

        Assert.Equal((RunStep.Set, 0, 1), (run.Step, run.Exercise, run.Set));
        Assert.Equal(T0, run.Started);
    }

    [Fact]
    public void ATapEndsTheSetAndTheRestBegins()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);

        run.Tap(After(40));

        Assert.Equal(RunStep.Rest, run.Step);
        Assert.Equal([new SetDone(0, 1, 10, TimeSpan.FromSeconds(40))], run.Done);
        Assert.Equal(TimeSpan.FromSeconds(45), run.RestLeft(After(40)));
        Assert.Equal(TimeSpan.FromSeconds(15), run.RestLeft(After(70)));
    }

    [Fact]
    public void TheRestEndsByItselfOnce()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        run.Tap(After(40));

        Assert.False(run.Tick(After(84)));
        Assert.True(run.Tick(After(85)));
        Assert.False(run.Tick(After(86)));

        Assert.Equal((RunStep.Set, 0, 2), (run.Step, run.Exercise, run.Set));
        Assert.Null(run.RestLeft(After(86)));
    }

    [Fact]
    public void ATapCutsARestShort()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        run.Tap(After(40));

        run.Tap(After(50));

        Assert.Equal((RunStep.Set, 0, 2), (run.Step, run.Exercise, run.Set));
        Assert.Single(run.Done);
    }

    [Fact]
    public void TheLastSetOfAnExerciseRestsThenMovesOn()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        for (var set = 0; set < 3; set++)
        {
            run.Tap(After(set * 100 + 40));
            Assert.Equal(RunStep.Rest, run.Step);
            run.Tap(After(set * 100 + 50));
        }

        Assert.Equal((RunStep.Set, 1, 1), (run.Step, run.Exercise, run.Set));
    }

    [Fact]
    public void AnExerciseWithNoRestGoesStraightOn()
    {
        var run = new SessionRun(Strength with { Exercises = [Plank, Squat] });
        run.Start(T0);

        run.Tap(After(40));

        Assert.Equal((RunStep.Set, 1, 1), (run.Step, run.Exercise, run.Set));
        Assert.Equal([new SetDone(0, 1, 0, TimeSpan.FromSeconds(40))], run.Done);
    }

    [Fact]
    public void TheLastSetEndsTheSession()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        var at = 0.0;
        while (run.Step != RunStep.Done)
        {
            at += 30;
            run.Tap(After(at));
        }

        Assert.Equal(SessionEnd.Done, run.How);
        Assert.Equal(After(at), run.Ended);
        Assert.Equal(6, run.Done.Count);
        Assert.Equal([(0, 1), (0, 2), (0, 3), (1, 1), (1, 2), (2, 1)], run.Done.Select(set => (set.Exercise, set.Set)));
        Assert.Equal([10, 10, 10, 8, 8, 0], run.Done.Select(set => set.Reps));
    }

    [Fact]
    public void StopEndsItEarlyAndKeepsWhatWasDone()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        run.Tap(After(40));

        run.Stop(After(60));

        Assert.Equal(RunStep.Done, run.Step);
        Assert.Equal(SessionEnd.Stopped, run.How);
        Assert.Equal(After(60), run.Ended);
        Assert.Single(run.Done);
        run.Tap(After(70));
        Assert.False(run.Tick(After(200)));
        Assert.Single(run.Done);
    }

    [Fact]
    public void StoppingBeforeStartIsNoSession()
    {
        var run = new SessionRun(Strength);

        run.Stop(After(5));

        Assert.Equal(RunStep.Ready, run.Step);
        Assert.Null(run.Ended);
    }

    [Fact]
    public void TextsComeThroughOnlyInARest()
    {
        var run = new SessionRun(Strength);
        Assert.True(run.TextsComeThrough);
        run.Start(T0);
        Assert.False(run.TextsComeThrough);
        run.Tap(After(40));
        Assert.True(run.TextsComeThrough);
        run.Tap(After(50));
        Assert.False(run.TextsComeThrough);
        run.Stop(After(60));
        Assert.True(run.TextsComeThrough);
    }

    [Fact]
    public void AClockThatStepsBackRecordsNoTimeBeforeTheStart()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);

        run.Tap(After(-30));

        Assert.Equal(TimeSpan.Zero, Assert.Single(run.Done).At);
    }
}
