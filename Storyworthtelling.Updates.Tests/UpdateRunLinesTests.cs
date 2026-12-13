namespace Storyworthtelling.Updates.Tests;

// Flyleaf's update runs for the log loop (plan §4.5): one line per app per run, not just the last summary
// sentence, so a signature mismatch that keeps an app back is visible app by app.
public class UpdateRunLinesTests
{
    [Fact]
    public void ARunNamesEveryAppAndItsOutcome()
    {
        var run = UpdateRunResult.Ran([
            new AppInstallResult("com.storyworthtelling.focusphone.communication", 200123, InstallOutcome.Installed),
            new AppInstallResult("com.storyworthtelling.pulp", 900045, InstallOutcome.Failed, "INSTALL_FAILED_UPDATE_INCOMPATIBLE"),
            new AppInstallResult("com.storyworthtelling.ledger", 100077, InstallOutcome.AlreadyCurrent),
        ]);

        Assert.Equal(
        [
            "UPDATE com.storyworthtelling.focusphone.communication 200123: Installed",
            "UPDATE com.storyworthtelling.pulp 900045: Failed — INSTALL_FAILED_UPDATE_INCOMPATIBLE",
            "UPDATE com.storyworthtelling.ledger 100077: AlreadyCurrent",
        ], run.Lines());
    }

    [Fact]
    public void ARunThatNeverReachedTheAppsSaysWhy()
    {
        Assert.Equal(["UPDATE run NoToken"], UpdateRunResult.NoToken().Lines());
        Assert.Equal(["UPDATE run FetchFailed — 401 Unauthorized"], UpdateRunResult.FetchFailed("401 Unauthorized").Lines());
        Assert.Equal(["UPDATE run Ran: nothing new"], UpdateRunResult.Ran([]).Lines());
    }

    // A run where one app failed used to log every app's line at WARN, so "Installed" and "AlreadyCurrent" read as
    // problems in the weekly digest. Each line now carries its own level.
    [Fact]
    public void OnlyTheAppThatFailedIsAProblem()
    {
        var run = UpdateRunResult.Ran([
            new AppInstallResult("com.storyworthtelling.focusphone.communication", 200123, InstallOutcome.Installed),
            new AppInstallResult("com.storyworthtelling.pulp", 900045, InstallOutcome.Failed, "INSTALL_FAILED_UPDATE_INCOMPATIBLE"),
            new AppInstallResult("com.storyworthtelling.ledger", 100077, InstallOutcome.AlreadyCurrent),
        ]);

        Assert.Equal([false, true, false], run.LeveledLines().Select(l => l.IsProblem));
        Assert.Equal(run.Lines(), run.LeveledLines().Select(l => l.Line));
    }

    [Fact]
    public void ARunThatCouldNotFetchIsAProblemAndOneWithNothingNewIsNot()
    {
        Assert.True(UpdateRunResult.FetchFailed("401 Unauthorized").LeveledLines().Single().IsProblem);
        Assert.False(UpdateRunResult.Ran([]).LeveledLines().Single().IsProblem);
        Assert.False(UpdateRunResult.NoToken().LeveledLines().Single().IsProblem);
    }
}
