using Storyworthtelling.Updates;

namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// Release 1 of the Hardcover move (Hardcover/HARDCOVER-PLAN.md §4): Hardcover is a suite app at band 2 as a phone
/// APK, and Flyleaf's custodian installs it the first time it appears on apps-latest, with no adb and no Admin wait.
/// Its watch row (band 11) is registered now so the Point installer can move to its package in release 2.
/// </summary>
public class HardcoverChannelTests
{
    private const string Flyleaf = "com.storyworthtelling.focusphone.launcher";

    [Fact]
    public void HardcoversPackageIsASuiteApp()
    {
        Assert.Equal("com.storyworthtelling.hardcover", SuiteApps.HardcoverPackage);
        Assert.True(SuiteApps.IsOwnApp(SuiteApps.HardcoverPackage));
    }

    [Fact]
    public void HardcoverIsBandTwoAndAloneThere()
    {
        var phone = Assert.Single(SuiteVersionBands.All, a => a.Package == SuiteApps.HardcoverPackage && a.Form == ApkForm.Phone);

        Assert.Equal(new AppVersionBand(SuiteApps.HardcoverPackage, 2, 0, ApkForm.Phone), phone);
        Assert.Single(SuiteVersionBands.All, a => a.Band == 2);
    }

    [Fact]
    public void HardcoversWatchAppIsInTheWatchBand()
    {
        var watch = Assert.Single(SuiteVersionBands.All, a => a.Package == SuiteApps.HardcoverPackage && a.Form == ApkForm.Watch);

        Assert.Equal(SuiteVersionBands.WatchBand, watch.Band);
    }

    [Fact]
    public void FlyleafInstallsHardcoverTheFirstTimeItIsPublished()
    {
        var hardcover = new ReleaseApk(7, new InstallCandidate(SuiteApps.HardcoverPackage, VersionCode.For(2, new DateTime(2026, 12, 18, 0, 0, 0, DateTimeKind.Utc)), ApkForm.Phone));

        var decision = Assert.Single(SiblingUpdatePlan.Decide(
            UpdateRole.Custodian, Flyleaf, ApkForm.Phone, [hardcover], new Dictionary<string, long>()));

        Assert.True(decision.Install);
    }
}
