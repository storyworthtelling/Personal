using Watch.Domain.Beat;
using Watch.Domain.Kit;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// The session's screens as the mockup draws them (P14 D3, W-7.1.3, A23): a set (its name, "Set 2 of 3", the reps, "Tap
/// anywhere when done"), a rest (the ring running down, "0:27", what comes next) and Done (the title, how long it took and
/// how many exercises). Nothing praises or scores (A29).
/// </summary>
public class SessionScreenTests
{
    [Fact]
    public void TheMockupsSet()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        run.Tap(T0.AddSeconds(40));
        run.Tap(T0.AddSeconds(85));

        var screen = SessionScreen.Set(Strength, run);

        Assert.Equal("Goblet squat", screen.Name);
        Assert.Equal("Set 2 of 3", screen.SetLine);
        Assert.Equal("10", screen.Big);
        Assert.Equal("reps", screen.Unit);
        Assert.Equal("Tap anywhere when done", screen.Prompt);
    }

    [Fact]
    public void AHeldSetShowsItsLength()
    {
        var run = new SessionRun(Strength with { Exercises = [Plank] });
        run.Start(T0);

        var screen = SessionScreen.Set(Strength with { Exercises = [Plank] }, run);

        Assert.Equal("Plank", screen.Name);
        Assert.Equal("Set 1 of 1", screen.SetLine);
        Assert.Equal("0:40", screen.Big);
        Assert.Null(screen.Unit);
    }

    [Fact]
    public void TheMockupsRest()
    {
        var run = new SessionRun(Strength);
        run.Start(T0);
        for (var set = 0; set < 2; set++)
        {
            run.Tap(T0.AddSeconds(set * 2));
            run.Tap(T0.AddSeconds(set * 2 + 1));
        }
        // The third squat is done: the rest before the push-ups, 45 s of it, 18 s gone.
        Assert.Equal(RunStep.Set, run.Step);
        run.Tap(T0.AddSeconds(100));
        var now = T0.AddSeconds(118);

        var screen = SessionScreen.Rest(Strength, run, now);

        Assert.Equal("Rest", SessionScreen.RestHeading);
        Assert.Equal("0:27", screen.Clock);
        Assert.Equal(27 / 45.0, screen.Fraction, 6);
        Assert.Equal("Next: push-up", screen.Next);
    }

    [Fact]
    public void TheClockRoundsUpSoItNeverShowsNoughtBeforeTheBuzz()
    {
        Assert.Equal("0:01", BeatWords.Clock(TimeSpan.FromMilliseconds(200)));
        Assert.Equal("0:00", BeatWords.Clock(TimeSpan.Zero));
        Assert.Equal("1:05", BeatWords.Clock(TimeSpan.FromSeconds(65)));
        Assert.Equal("12:00", BeatWords.Clock(TimeSpan.FromMinutes(12)));
    }

    [Fact]
    public void TheMockupsDone()
    {
        var workout = Strength with { Exercises = [Squat, PushUp, Plank, Squat, PushUp] };

        var screen = SessionScreen.Done(workout, T0, T0.AddMinutes(38).AddSeconds(20));

        Assert.Equal("Strength", screen.Title);
        Assert.Equal("38 min · 5 exercises", screen.Summary);
    }

    [Theory]
    [InlineData(20, 1, "Under a minute · 1 exercise")]
    [InlineData(65 * 60, 2, "1 h 5 min · 2 exercises")]
    [InlineData(120 * 60, 3, "2 h · 3 exercises")]
    public void LengthsAndCountsAreTheWatchsShortWords(int seconds, int exercises, string words)
    {
        Assert.Equal(words, BeatWords.Summary(TimeSpan.FromSeconds(seconds), exercises));
    }

    [Fact]
    public void TheDoneLinesAreTheMockups()
    {
        Assert.Equal("Sent to your phone", BeatWords.Sent);
        Assert.Equal("Sending to your phone.", BeatWords.Sending);
        Assert.Equal("Waiting for your phone.", BeatWords.Waiting);
        Assert.Equal("Start", BeatWords.Start);
        Assert.Equal("Stop", BeatWords.Stop);
        Assert.Equal("Stopping", BeatWords.Stopping);
        Assert.Equal("Tap to undo", BeatWords.TapToUndo);
        foreach (var line in new[] { BeatWords.Sent, BeatWords.Sending, BeatWords.Waiting, BeatWords.TapWhenDone, BeatWords.RestDay })
        {
            Assert.Equal(WatchTextVerdict.Fits, WatchText.Check(line));
        }
    }
}
