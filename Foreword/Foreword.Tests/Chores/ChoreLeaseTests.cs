using Foreword.Domain.Chores;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreLeaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheOwnersInstallAlwaysPlans()
    {
        Assert.True(ChoreLease.MayPlan(PlanRole.Owner, null, Now, ChoreLease.DefaultLength));
    }

    [Fact]
    public void ThePartnerFollowsWhileTheOwnerIsHeardFrom()
    {
        Assert.False(ChoreLease.MayPlan(PlanRole.Partner, Now.AddHours(-3), Now, ChoreLease.DefaultLength));
    }

    [Fact]
    public void ThePartnerPlansOnceTheOwnerHasBeenSilentPastTheLease()
    {
        Assert.True(ChoreLease.MayPlan(PlanRole.Partner, Now.AddHours(-49), Now, ChoreLease.DefaultLength));
        Assert.False(ChoreLease.MayPlan(PlanRole.Partner, Now.AddHours(-47), Now, ChoreLease.DefaultLength));
    }

    /// <summary>A partner that has never heard the owner cannot tell silence from a first run, and a double plan is the silent mistake.</summary>
    [Fact]
    public void ThePartnerNeverPlansHavingNeverHeardTheOwner()
    {
        Assert.False(ChoreLease.MayPlan(PlanRole.Partner, null, Now, ChoreLease.DefaultLength));
    }

    [Fact]
    public void AnOwnerBeatFromTheFutureCountsAsAlive()
    {
        Assert.False(ChoreLease.MayPlan(PlanRole.Partner, Now.AddDays(5), Now, ChoreLease.DefaultLength));
    }

    [Fact]
    public void AnUnknownRoleDoesNotPlan()
    {
        Assert.False(ChoreLease.MayPlan(PlanRole.Unknown, null, Now, ChoreLease.DefaultLength));
    }

    [Fact]
    public void ALeaseShorterThanADayIsRefused()
    {
        Assert.False(ChoreLease.MayPlan(PlanRole.Partner, Now.AddDays(-9), Now, TimeSpan.FromHours(2)));
    }
}
