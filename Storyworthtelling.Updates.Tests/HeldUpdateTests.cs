using Storyworthtelling.Updates;
using Xunit;

namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// A new Flyleaf held by the cool-off (<see cref="SelfUpdateCoolOff"/>) is a deliberate wait, not a failed install:
/// the run that held it, and the tap that started the run, must not read as a failure (log loop, week of 2026-12-20).
/// </summary>
public class HeldUpdateTests
{
    private const string Self = "com.storyworthtelling.focusphone.launcher";

    private static UpdateRunResult InstalledOneHeldSelf() => UpdateRunResult.Ran(
    [
        new AppInstallResult("com.storyworthtelling.pulp", 900045, InstallOutcome.Installed),
        new AppInstallResult(Self, 100128, InstallOutcome.Held, "A new Flyleaf waits until Jan 4."),
    ]);

    [Fact]
    public void AHeldBuildIsNotAFailure()
    {
        Assert.False(InstalledOneHeldSelf().AnyFailed);
    }

    [Fact]
    public void AHeldBuildsLineIsNotAProblem()
    {
        Assert.All(InstalledOneHeldSelf().LeveledLines(), line => Assert.False(line.IsProblem));
    }

    [Fact]
    public void TheSummaryNamesTheWaitAndNotAFailedInstall()
    {
        var summary = InstalledOneHeldSelf().Summarize();
        Assert.DoesNotContain("couldn’t install", summary);
        Assert.Contains("Installed 1 update.", summary);
        Assert.Contains("A new Flyleaf waits until Jan 4.", summary);
    }

    [Fact]
    public void ARunThatOnlyHeldFlyleafIsNotUpToDate()
    {
        var run = UpdateRunResult.Ran([new AppInstallResult(Self, 100128, InstallOutcome.Held, "A new Flyleaf waits until Jan 4.")]);
        Assert.Equal("A new Flyleaf waits until Jan 4.", run.Summarize());
    }

    [Fact]
    public void AHeldBuildIsLookedAtAgainNextPoll()
    {
        Assert.False(InstallOutcomes.ShouldMarkProcessed(InstallOutcome.Held));
    }

    [Fact]
    public void FlyleafRecordsTheCoolOffAsHeldNotFailed()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "UpdateService.cs"));
        var hold = source.IndexOf("SelfUpdateCoolOff.Decide(", StringComparison.Ordinal);
        Assert.True(hold >= 0, "UpdateService no longer asks SelfUpdateCoolOff");
        var branch = source.Substring(hold, source.IndexOf("continue;", hold, StringComparison.Ordinal) - hold);
        Assert.Contains("InstallOutcome.Held", branch);
        Assert.DoesNotContain("InstallOutcome.Failed", branch);
    }

    // Flyleaf was downloaded whole 43 times in a week only to be told to wait. Its sidecar names it and its version, so the
    // wait is known before a byte is fetched; the check on the APK itself stays, as the last word.
    [Fact]
    public void AFlyleafThatMustWaitIsNotDownloaded()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "UpdateService.cs"));
        var first = source.IndexOf("SelfUpdateCoolOff.Decide(", StringComparison.Ordinal);
        var download = source.IndexOf("await DownloadAsync(", StringComparison.Ordinal);

        Assert.True(first >= 0 && first < download, "The wait is asked about only after the APK is downloaded.");
        Assert.True(source.LastIndexOf("SelfUpdateCoolOff.Decide(", StringComparison.Ordinal) > download, "The APK itself is no longer asked.");
    }

    private static string RepoRoot()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CLAUDE.md")))
        {
            root = Path.GetDirectoryName(root);
        }
        return root!;
    }
}
