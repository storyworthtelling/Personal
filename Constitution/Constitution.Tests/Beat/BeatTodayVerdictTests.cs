using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 E3, W-9.2.1: her phone answers her watch. A phone where nobody is marked as the person it delivers for has no week to read,
/// and the weekly log must say that, not that the week would not read: the fix on her phone is a setup step (Household → who this
/// phone delivers for), not a damaged file. Neither is answered, so the wrist keeps what it has and asks again.
/// </summary>
public class BeatTodayVerdictTests
{
    [Fact]
    public void NoOwnerMarkedIsSaidAsSuchAndComesBeforeTheMissingWeek()
    {
        Assert.Equal(BeatOutcome.NoOwner, BeatTodayVerdict.Of(noOwner: true, hasToday: false));
    }

    [Fact]
    public void AnUnreadableWeekIsNoPlan()
    {
        Assert.Equal(BeatOutcome.NoPlan, BeatTodayVerdict.Of(noOwner: false, hasToday: false));
    }

    [Fact]
    public void AReadWeekIsAnswered()
    {
        Assert.Equal(BeatOutcome.Answered, BeatTodayVerdict.Of(noOwner: false, hasToday: true));
    }

    [Theory]
    [InlineData(BeatOutcome.NoOwner, true)]
    [InlineData(BeatOutcome.NoPlan, true)]
    [InlineData(BeatOutcome.Answered, false)]
    public void OnlyAnAnswerIsSent(BeatOutcome outcome, bool unanswered)
    {
        Assert.Equal(unanswered, BeatTodayVerdict.LeavesUnanswered(outcome));
    }
}
