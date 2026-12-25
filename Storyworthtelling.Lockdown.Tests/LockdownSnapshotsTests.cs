using System.Text.Json;
using Storyworthtelling.Lockdown;

namespace Storyworthtelling.Lockdown.Tests;

/// <summary>
/// The fail-closed rules (Hardcover plan §5.3, H23): two copies of the lockdown merge toward the stricter, and a
/// phone with nothing readable takes the strictest lockdown there is. Invented packages throughout.
/// </summary>
public class LockdownSnapshotsTests
{
    private static readonly TimeSpan Default = TimeSpan.FromHours(6);
    private static readonly DateTimeOffset Monday = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Tuesday = Monday.AddDays(1);

    private static LockdownSnapshot Newer() => LockdownSnapshotCodecTests.Sample() with
    {
        WrittenAtUtc = Tuesday,
        UnlockDelay = TimeSpan.FromHours(2),
        SuspendedApps = ["com.example.game"],
        ApprovedApps = ["com.example.notes"],
        PlayRatings = JsonDocument.Parse("""{"from":"newer"}""").RootElement,
    };

    private static LockdownSnapshot Older() => LockdownSnapshotCodecTests.Sample() with
    {
        WrittenAtUtc = Monday,
        UnlockDelay = null,
        DebuggingLockedDown = false,
        SuspendedApps = ["com.example.chat"],
        ApprovedApps = ["com.example.notes", "com.example.maps"],
        PlayRatings = JsonDocument.Parse("""{"from":"older"}""").RootElement,
    };

    [Fact]
    public void TheSuspendListsAreJoined()
    {
        var merged = LockdownSnapshots.Merge(Newer(), Older(), Default);

        Assert.Equal(["com.example.chat", "com.example.game"], merged.SuspendedApps);
    }

    [Fact]
    public void TheLongerAdminDelayWinsAndUnsetMeansTheDefault()
    {
        Assert.Equal(Default, LockdownSnapshots.Merge(Newer(), Older(), Default).UnlockDelay);
        Assert.Equal(TimeSpan.FromHours(8),
            LockdownSnapshots.Merge(Newer(), Older() with { UnlockDelay = TimeSpan.FromHours(8) }, Default).UnlockDelay);
    }

    [Fact]
    public void DebuggingOnceLockedStaysLocked()
    {
        Assert.True(LockdownSnapshots.Merge(Older(), Newer(), Default).DebuggingLockedDown);
        Assert.True(LockdownSnapshots.Merge(Newer(), Older(), Default).DebuggingLockedDown);
    }

    [Fact]
    public void TheRatingsAndTheRestComeFromTheNewer()
    {
        var merged = LockdownSnapshots.Merge(Older(), Newer(), Default);

        Assert.Equal("newer", merged.PlayRatings!.Value.GetProperty("from").GetString());
        Assert.Equal(["com.example.notes"], merged.ApprovedApps);
        Assert.Equal(Tuesday, merged.WrittenAtUtc);
    }

    [Fact]
    public void TheMergeIsTheSameWhicheverWayRoundItIsAsked()
    {
        Assert.Equal(
            LockdownSnapshotCodec.Fingerprint(LockdownSnapshots.Merge(Newer(), Older(), Default)),
            LockdownSnapshotCodec.Fingerprint(LockdownSnapshots.Merge(Older(), Newer(), Default)));
    }

    [Fact]
    public void TheStrictestApprovesNothingAndNeverSeedsFromWhatIsInstalled()
    {
        var strictest = LockdownSnapshots.Strictest;

        Assert.Empty(strictest.ApprovedApps);
        // Seeded, so nothing approves whatever happens to be installed on the next pass.
        Assert.True(strictest.ApprovedAppsSeeded);
        Assert.True(strictest.DebuggingLockedDown);
        Assert.Empty(strictest.SignInSites);
        Assert.Null(strictest.UnlockDelay);
        Assert.Null(strictest.PlayRatings);
    }
}
