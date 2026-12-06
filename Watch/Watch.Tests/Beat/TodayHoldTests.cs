using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Today's answer, held in memory only (P14 D3): shown only on its own day, asked again when the day turns or when it is
/// more than <see cref="TodayHold.Fresh"/> old, and gone with the process.
/// </summary>
public class TodayHoldTests
{
    private static readonly BeatToday Today = new(Day, Strength, MorningChange.None);

    [Fact]
    public void NothingHeldIsAsked()
    {
        var hold = new TodayHold();

        Assert.Null(hold.For(Day));
        Assert.True(hold.NeedsAsk(Day, T0));
    }

    [Fact]
    public void AFreshAnswerIsShownAndNotAskedAgain()
    {
        var hold = new TodayHold();
        hold.Keep(Today, T0);

        Assert.Same(Today, hold.For(Day));
        Assert.False(hold.NeedsAsk(Day, T0 + TodayHold.Fresh - TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void AStaleAnswerIsShownWhileItIsAskedAgain()
    {
        var hold = new TodayHold();
        hold.Keep(Today, T0);

        Assert.Same(Today, hold.For(Day));
        Assert.True(hold.NeedsAsk(Day, T0 + TodayHold.Fresh));
    }

    [Fact]
    public void YesterdaysAnswerIsNeverShown()
    {
        var hold = new TodayHold();
        hold.Keep(Today, T0);

        Assert.Null(hold.For(Day.AddDays(1)));
        Assert.True(hold.NeedsAsk(Day.AddDays(1), T0.AddMinutes(1)));
    }

    [Fact]
    public void TheWorkoutStartedIsTheOneHeld()
    {
        var hold = new TodayHold();
        hold.Keep(Today, T0);

        Assert.Same(Strength, hold.For(Day)!.Workout);
    }
}
