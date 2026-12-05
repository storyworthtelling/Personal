using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Today's workout as the mockup draws it (P14 D3, W-7.1.2, A25): the title, its length and how many exercises, Start, and
/// what the morning changed under it; a rest day with no Start; and one plain sentence while the phone is asked or when it
/// cannot be reached, under the last answer when there is one.
/// </summary>
public class TodayScreenTests
{
    [Fact]
    public void TheMockupsWorkout()
    {
        var workout = Strength with { Exercises = [BeatFixtures.Squat, BeatFixtures.PushUp, BeatFixtures.Plank, BeatFixtures.Squat, BeatFixtures.PushUp] };

        var screen = TodayScreen.Of(new BeatToday(Day, workout, new MorningChange(ChangeKind.Swapped, BeatKind.Run)), null, asking: false);

        Assert.Equal("Strength", screen.Title);
        Assert.Equal("35 min · 5 exercises", screen.Summary);
        Assert.Equal("Swapped from a run", screen.Change);
        Assert.True(screen.Startable);
        Assert.Null(screen.Quiet);
    }

    [Fact]
    public void ARestDayHasNoStart()
    {
        var screen = TodayScreen.Of(new BeatToday(Day, null, new MorningChange(ChangeKind.Skipped, BeatKind.Walk)), null, asking: false);

        Assert.Equal("Rest day", screen.Title);
        Assert.Null(screen.Summary);
        Assert.Equal("Today’s walk was skipped", screen.Change);
        Assert.False(screen.Startable);
    }

    [Fact]
    public void WhileThePhoneIsAskedTheScreenSaysSo()
    {
        var screen = TodayScreen.Of(null, null, asking: true);

        Assert.Null(screen.Title);
        Assert.False(screen.Startable);
        Assert.Equal("Asking your phone.", screen.Quiet);
    }

    [Theory]
    [InlineData(BeatTrouble.NoPhone, "Your phone isn’t in reach.")]
    [InlineData(BeatTrouble.NoAnswer, "Your phone didn’t answer.")]
    [InlineData(BeatTrouble.Unreadable, "This watch can’t read what your phone sent.")]
    public void APhoneOutOfReachIsOnePlainSentence(BeatTrouble trouble, string sentence)
    {
        var screen = TodayScreen.Of(null, trouble, asking: false);

        Assert.Null(screen.Title);
        Assert.False(screen.Startable);
        Assert.Equal(sentence, screen.Quiet);
    }

    [Fact]
    public void TheLastAnswerStaysWhenTheNextAskFails()
    {
        var screen = TodayScreen.Of(new BeatToday(Day, Strength, MorningChange.None), BeatTrouble.NoPhone, asking: false);

        Assert.Equal("Strength", screen.Title);
        Assert.True(screen.Startable);
        Assert.Null(screen.Change);
        Assert.Equal("Your phone isn’t in reach.", screen.Quiet);
    }

    [Fact]
    public void EveryLineIsOneSentence()
    {
        foreach (var trouble in Enum.GetValues<BeatTrouble>())
        {
            Assert.Equal(Watch.Domain.Kit.WatchTextVerdict.Fits, Watch.Domain.Kit.WatchText.Check(TodayScreen.Of(null, trouble, false).Quiet!));
        }
        Assert.Equal(Watch.Domain.Kit.WatchTextVerdict.Fits, Watch.Domain.Kit.WatchText.Check(TodayScreen.Of(null, null, true).Quiet!));
    }
}
