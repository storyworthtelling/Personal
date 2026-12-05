using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// When the wrist tries again to hand a held session back (P14 D3, A29): at once when it finishes, when Beat opens a minute
/// or more after the last try, and when the phone comes near once its backing-off wait has passed; the wait doubles from a
/// minute to at most half an hour. A watch holds at most <see cref="HandBackPace.MostHeld"/> sessions; past it the oldest go.
/// </summary>
public class HandBackPaceTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(5, 16)]
    [InlineData(6, 30)]
    [InlineData(40, 30)]
    public void TheWaitDoublesToHalfAnHour(int failures, int minutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), HandBackPace.Wait(failures));
    }

    [Fact]
    public void AFinishedSessionGoesAtOnce()
    {
        Assert.True(HandBackPace.Due(HandBackCue.Finished, 5, T0, T0));
    }

    [Fact]
    public void ASessionNeverTriedGoesOnAnyCue()
    {
        Assert.True(HandBackPace.Due(HandBackCue.Opened, 0, null, T0));
        Assert.True(HandBackPace.Due(HandBackCue.PhoneNear, 0, null, T0));
    }

    [Fact]
    public void OpeningBeatTriesAgainAfterAMinute()
    {
        Assert.False(HandBackPace.Due(HandBackCue.Opened, 6, T0, T0.AddSeconds(59)));
        Assert.True(HandBackPace.Due(HandBackCue.Opened, 6, T0, T0.AddMinutes(1)));
    }

    [Fact]
    public void ThePhoneComingNearWaitsOutTheBackOff()
    {
        // A phone flickering in and out of reach would otherwise send the same session every few seconds.
        Assert.False(HandBackPace.Due(HandBackCue.PhoneNear, 3, T0, T0.AddMinutes(3)));
        Assert.True(HandBackPace.Due(HandBackCue.PhoneNear, 3, T0, T0.AddMinutes(4)));
    }

    [Fact]
    public void PastTheMostHeldTheOldestGo()
    {
        var held = Enumerable.Range(0, HandBackPace.MostHeld + 3).Select(index => $"beat-{index}").ToList();

        Assert.Equal(["beat-0", "beat-1", "beat-2"], HandBackPace.LetGo(held));
        Assert.Empty(HandBackPace.LetGo(held.Take(HandBackPace.MostHeld).ToList()));
    }
}
