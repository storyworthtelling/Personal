using Hardcover.Domain.Policy;
using Storyworthtelling.Updates;

namespace Hardcover.Tests.Policy;

/// <summary>
/// H17 and H20: Hardcover and Flyleaf cannot be uninstalled, Flyleaf is home, Hardcover's browser handles the
/// web, and Hardcover never suspends itself.
/// </summary>
public class UninstallAndPinningTests
{
    [Fact]
    public void HardcoverAndFlyleafCannotBeUninstalled()
    {
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary());

        Assert.Equal(
            new HashSet<string> { SuiteApps.HardcoverPackage, PolicyContext.LauncherPackage },
            plan.UninstallBlocked.ToHashSet());
    }

    [Fact]
    public void FlyleafIsHomeAndHardcoversBrowserHandlesTheWeb()
    {
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary());

        Assert.Equal(PolicyContext.LauncherPackage, plan.PinnedHomePackage);
        Assert.Equal(HardcoverContract.BrowserActivity, plan.PinnedWebHandler);
        Assert.Equal(HardcoverContract.BrowserActivity, RestrictedBrowserHandoff.Activity);
        Assert.Equal(SuiteApps.HardcoverPackage, RestrictedBrowserHandoff.Package);
    }

    [Fact]
    public void HardcoverIsNeverSuspended()
    {
        var context = PolicyContexts.Ordinary() with
        {
            BlockedPackages = new HashSet<string> { SuiteApps.HardcoverPackage },
            UnapprovedPackages = new HashSet<string> { SuiteApps.HardcoverPackage },
        };

        Assert.DoesNotContain(SuiteApps.HardcoverPackage, PolicyPlanBuilder.Build(context).SuspendedPackages);
    }
}
