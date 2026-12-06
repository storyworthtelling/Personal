using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Release D fix round, part 2: the session lives in a foreground service of type health, not on its screen. Its rules: whether
/// the platform lets the service be foreground (a health service needs the heart or steps granted), how often it looks at the
/// clock, when a set has been left so long that Do Not Disturb is let go, when a session has run past the longest one, and what
/// Today does when it comes back while a session may be running.
/// </summary>
public class SessionKeepTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    public void AHealthServiceNeedsTheHeartOrTheSteps(bool heart, bool steps, bool possible)
    {
        Assert.Equal(possible, SessionKeep.CanBeForeground(heart, steps));
    }

    [Fact]
    public void TheServiceLooksQuicklyOnlyWhileTheScreenIsWatched()
    {
        Assert.Equal(BeatWaits.Ticker, SessionKeep.Ticker(watched: true));
        Assert.Equal(TimeSpan.FromSeconds(1), SessionKeep.Ticker(watched: false));
    }

    [Fact]
    public void ARepsSetIsIdleAfterTwentyMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(20), SessionKeep.IdleAfter);
        Assert.False(SessionKeep.SetIdle(Squat, TimeSpan.FromMinutes(19)));
        Assert.True(SessionKeep.SetIdle(Squat, TimeSpan.FromMinutes(20)));
    }

    [Fact]
    public void ALongTimedSetIsIdleOnlyPastTwiceItsLength()
    {
        // A run is one set as long as the run: idle only at twice its length.
        var run = Run.Exercises[0];

        Assert.False(SessionKeep.SetIdle(run, TimeSpan.FromMinutes(59)));
        Assert.True(SessionKeep.SetIdle(run, TimeSpan.FromMinutes(60)));
    }

    [Fact]
    public void ASessionPastTheLongestIsOverdue()
    {
        Assert.False(SessionKeep.Overdue(BeatLimits.Session - TimeSpan.FromSeconds(1)));
        Assert.True(SessionKeep.Overdue(BeatLimits.Session));
    }

    [Fact]
    public void TodayHandsBackToASessionItsServiceKeeps()
    {
        var step = TodayResume.Decide(live: true, kept: true, holdsQuiet: true);

        Assert.True(step.OpenSession);
        Assert.True(step.QuietInSet);
        Assert.False(step.EndStale);
    }

    [Fact]
    public void TodayPutsDoNotDisturbBackWhenTheLiveSessionIsResting()
    {
        // The resume path used to skip Do Not Disturb altogether while a session was live.
        var step = TodayResume.Decide(live: true, kept: true, holdsQuiet: false);

        Assert.True(step.OpenSession);
        Assert.False(step.QuietInSet);
    }

    [Fact]
    public void ALiveSessionNoServiceKeepsIsEndedAndDoNotDisturbPutBack()
    {
        var step = TodayResume.Decide(live: true, kept: false, holdsQuiet: true);

        Assert.False(step.OpenSession);
        Assert.False(step.QuietInSet);
        Assert.True(step.EndStale);
    }

    [Fact]
    public void WithNoSessionDoNotDisturbIsPutBack()
    {
        var step = TodayResume.Decide(live: false, kept: false, holdsQuiet: false);

        Assert.False(step.OpenSession);
        Assert.False(step.QuietInSet);
        Assert.False(step.EndStale);
    }
}
