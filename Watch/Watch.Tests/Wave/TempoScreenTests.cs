using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Match your steps (P14 C5, W-6.1.9): turned on and off on the wrist, the step sensor asked for on screen, a refusal said where
/// it happened, and what the steps come to said plainly.
/// </summary>
public class TempoScreenTests
{
    [Fact]
    public void AWatchWithNoStepCounterSaysSo()
    {
        var view = TempoScreen.Of(sensor: false, StepAccess.Granted, on: false, playingHere: false, stepsPerMinute: null);

        Assert.Equal(WaveWords.CantCountSteps, view.Sentence);
        Assert.Equal(TempoAction.None, view.Action);
        Assert.Null(view.Label);
    }

    [Fact]
    public void OffItOffersToTurnOn()
    {
        var view = TempoScreen.Of(true, StepAccess.Unasked, false, false, null);

        Assert.Equal(WaveWords.StepsOff, view.Sentence);
        Assert.Equal(TempoAction.TurnOn, view.Action);
        Assert.Equal(WaveWords.TurnOn, view.Label);
    }

    [Fact]
    public void ARefusalIsSaidWhereItHappened()
    {
        var view = TempoScreen.Of(true, StepAccess.Refused, false, false, null);

        Assert.Equal(WaveWords.StepsRefused, view.Sentence);
        Assert.Equal(TempoAction.TurnOn, view.Action);
        Assert.Equal(WaveWords.AskAgain, view.Label);
    }

    [Fact]
    public void OnWithMusicElsewhereItSaysWhenItWorks()
    {
        var view = TempoScreen.Of(true, StepAccess.Granted, true, false, null);

        Assert.Equal(WaveWords.StepsWaiting, view.Sentence);
        Assert.Equal(TempoAction.TurnOff, view.Action);
        Assert.Equal(WaveWords.TurnOff, view.Label);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(40)]
    public void OnAndStillItAsksForAWalk(int? stepsPerMinute)
    {
        Assert.Equal(WaveWords.StepsStill, TempoScreen.Of(true, StepAccess.Granted, true, true, stepsPerMinute).Sentence);
    }

    [Fact]
    public void OnAndMovingItSaysTheSteps()
    {
        Assert.Equal("112 steps a minute", TempoScreen.Of(true, StepAccess.Granted, true, true, 112).Sentence);
    }

    [Fact]
    public void TheWordsAreWaves()
    {
        Assert.Equal("Match your steps", WaveWords.MatchSteps);
        foreach (var words in new[] { WaveWords.CantCountSteps, WaveWords.StepsOff, WaveWords.StepsRefused, WaveWords.StepsWaiting, WaveWords.StepsStill })
        {
            Assert.EndsWith(".", words, StringComparison.Ordinal);
            Assert.DoesNotContain('!', words);
            Assert.DoesNotMatch("(?i)tidal|drive|spotify|google|score|wave|please", words);
        }
    }

    [Fact]
    public void ANewCountRedrawsOnlyTheSentence()
    {
        // Fix round, finding 10: the once-a-second redraw rebuilds the rows only when the button changes.
        var before = TempoScreen.Of(true, StepAccess.Granted, true, true, 120);
        var after = TempoScreen.Of(true, StepAccess.Granted, true, true, 140);

        Assert.False(TempoScreen.Rebuilds(before, after));
    }

    [Fact]
    public void ANewButtonRebuildsTheRows()
    {
        var on = TempoScreen.Of(true, StepAccess.Granted, true, true, 120);
        var off = TempoScreen.Of(true, StepAccess.Granted, false, true, 120);

        Assert.True(TempoScreen.Rebuilds(on, off));
        Assert.True(TempoScreen.Rebuilds(null, on));
    }
}
