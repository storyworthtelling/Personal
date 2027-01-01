using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Lockdown;

namespace Hardcover.Tests.Lockdown;

/// <summary>
/// Release 3: once Hardcover is the owner, every Admin act edits the lockdown it holds, and that copy is what it
/// enforces and writes to Drive. Each edit is stamped, so the copy is newer than Drive's until it is written.
/// </summary>
public class LockdownEditsTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly LockdownSnapshot Start = new()
    {
        WrittenAtUtc = Now.AddDays(-3),
        ApprovedAppsSeeded = true,
        ApprovedApps = ["com.example.notes"],
        SuspendedApps = ["com.example.game"],
    };

    [Fact]
    public void ApprovingAddsOnceAndStamps()
    {
        var edited = LockdownEdits.Approve(Start, "com.example.maps", Now);
        Assert.Equal(["com.example.maps", "com.example.notes"], edited.ApprovedApps);
        Assert.Equal(Now, edited.WrittenAtUtc);
        Assert.Equal(edited.ApprovedApps, LockdownEdits.Approve(edited, "com.example.maps", Now).ApprovedApps);
    }

    [Fact]
    public void SuspendingTakesOnlyWhatTheOwnerMayBlock()
    {
        Assert.Contains("com.example.video", LockdownEdits.Suspend(Start, "com.example.video", Now).SuspendedApps);
        // Google's and the suite's own apps are never suspended, whoever asks.
        Assert.DoesNotContain("com.google.android.gm", LockdownEdits.Suspend(Start, "com.google.android.gm", Now).SuspendedApps);
        Assert.DoesNotContain("com.storyworthtelling.pulp", LockdownEdits.Suspend(Start, "com.storyworthtelling.pulp", Now).SuspendedApps);
    }

    [Fact]
    public void UnsuspendingLetsGo()
    {
        Assert.Empty(LockdownEdits.Unsuspend(Start, "com.example.game", Now).SuspendedApps);
    }

    [Fact]
    public void SitesAndAccountsAreReplacedWholeAndSorted()
    {
        var edited = LockdownEdits.SignInSites(Start, ["b.example.com", "a.example.com", "a.example.com"], Now);
        Assert.Equal(["a.example.com", "b.example.com"], edited.SignInSites);
        Assert.Equal(["1", "2"], LockdownEdits.ResetProtection(Start, ["2", "1"], Now).ResetProtectionAccounts);
    }

    [Fact]
    public void TheDelayAndDebuggingAreKept()
    {
        Assert.Equal(TimeSpan.FromHours(8), LockdownEdits.UnlockDelay(Start, TimeSpan.FromHours(8), Now).UnlockDelay);
        Assert.True(LockdownEdits.LockDebugging(Start, Now).DebuggingLockedDown);
    }

    [Fact]
    public void RatingsAreKeptAsTheirCodecWroteThem()
    {
        var edited = LockdownEdits.Ratings(Start, "{\"entries\":[]}", Now);
        Assert.Equal("{\"entries\":[]}", edited.PlayRatings!.Value.GetRawText());
    }
}
