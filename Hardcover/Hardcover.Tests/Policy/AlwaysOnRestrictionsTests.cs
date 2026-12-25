using Hardcover.Domain.Apps;
using Hardcover.Domain.Policy;
using Storyworthtelling.Updates;

namespace Hardcover.Tests.Policy;

/// <summary>
/// H42: what the lockdown always holds. A build that loosened any of these would reach the phone a week after it
/// was published, so each one is pinned here: loosening it has to be an edit to this file, in review, not a
/// side effect of something else.
/// </summary>
public class AlwaysOnRestrictionsTests
{
    public static TheoryData<bool> AdminOrNot => new() { false, true };

    [Theory]
    [MemberData(nameof(AdminOrNot))]
    public void NoVpnNoUnknownSourcesNoSafeBootNoFactoryResetWhateverAdminSays(bool admin)
    {
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary(adminModeActive: admin));

        Assert.Contains(AndroidUserRestrictions.NoConfigVpn, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoInstallUnknownSources, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoSafeBoot, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoFactoryReset, plan.UserRestrictions);
        Assert.Contains(AndroidUserRestrictions.NoDebuggingFeatures, plan.UserRestrictions);
        Assert.True(plan.DisableStatusBar);
        Assert.Equal(PolicyPlanBuilder.FamilyDnsHost, plan.PrivateDnsHost);
    }

    [Fact]
    public void DebuggingIsLockedFromTheFirstPass()
    {
        // H45: immediately, as today. A context that says debugging was never locked down still locks it.
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary(debuggingLockedDown: false));

        Assert.Contains(AndroidUserRestrictions.NoDebuggingFeatures, plan.UserRestrictions);
    }

    [Theory]
    [MemberData(nameof(AdminOrNot))]
    public void TheHotspotIsClosedUnlessTheGateOpensIt(bool admin)
    {
        Assert.Contains(AndroidUserRestrictions.NoConfigTethering,
            PolicyPlanBuilder.Build(PolicyContexts.Ordinary(adminModeActive: admin)).UserRestrictions);
        Assert.DoesNotContain(AndroidUserRestrictions.NoConfigTethering,
            PolicyPlanBuilder.Build(PolicyContexts.Ordinary(hotspotOpen: true)).UserRestrictions);
    }

    [Fact]
    public void ChromeRunsOnlyInAdminModeAndIsLockedToTheSignInHostsThere()
    {
        var closed = PolicyPlanBuilder.Build(PolicyContexts.Ordinary());
        Assert.Contains(PolicyContext.LoginBrowserPackage, closed.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.LoginBrowserPackage, closed.RunnablePackages);

        var open = PolicyPlanBuilder.Build(PolicyContexts.Ordinary(adminModeActive: true));
        Assert.DoesNotContain(PolicyContext.LoginBrowserPackage, open.SuspendedPackages);
        Assert.True(open.LoginBrowser.BlockNonAllowlisted);
        Assert.DoesNotContain("google.com", open.LoginBrowser.AllowedUrlPatterns);
    }

    [Theory]
    [MemberData(nameof(AdminOrNot))]
    public void ANeverVisibleAppStaysSuspended(bool admin)
    {
        Assert.Contains("com.example.game",
            PolicyPlanBuilder.Build(PolicyContexts.Ordinary(adminModeActive: admin)).SuspendedPackages);
    }

    [Fact]
    public void MatureAndAdultsOnlyAreNeverVisible()
    {
        Assert.True(PlayRating.IsMature(ContentRating.Mature));
        Assert.True(PlayRating.IsMature(ContentRating.AdultsOnly));
        Assert.False(PlayRating.IsMature(ContentRating.Teen));
    }

    [Fact]
    public void HardcoversOwnBuildsWaitAtLeastSevenDays()
    {
        Assert.True(SelfUpdateHold.For(SuiteApps.HardcoverPackage) >= TimeSpan.FromDays(7));
    }
}
