using Codex.Domain.Apps;
using Codex.Infrastructure.Apps;
using Codex.Infrastructure.Lockdown;
using Storyworthtelling.Lockdown;
using Xunit;

namespace Codex.Tests.Lockdown;

public class LockdownBackupPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static LockdownInputs Inputs(IEnumerable<string>? blocked = null, RatingBook? ratings = null) => new(
        UnlockDelay: TimeSpan.FromHours(6),
        DebuggingLockedDown: true,
        ApprovedAppsSeeded: true,
        ApprovedApps: ["com.example.notes"],
        BlockedPackages: blocked ?? ["com.example.game"],
        SignInSites: ["signin.example.com"],
        ResetProtectionAccounts: ["100000000000000000001"],
        Ratings: ratings ?? RatingBook.Empty);

    [Fact]
    public void TheSnapshotCarriesTheOwnersChoices()
    {
        var snapshot = LockdownBackupPlan.Snapshot(Inputs(), Now);

        Assert.Equal(Now, snapshot.WrittenAtUtc);
        Assert.Equal(TimeSpan.FromHours(6), snapshot.UnlockDelay);
        Assert.True(snapshot.DebuggingLockedDown);
        Assert.True(snapshot.ApprovedAppsSeeded);
        Assert.Equal(["com.example.notes"], snapshot.ApprovedApps);
        Assert.Equal(["signin.example.com"], snapshot.SignInSites);
        Assert.Equal(["100000000000000000001"], snapshot.ResetProtectionAccounts);
    }

    // Only the blocks that are suspensions cross: a blocked Google or suite app is a shelf hide, which stays
    // Flyleaf's (Unshelf) and is never something Hardcover suspends.
    [Fact]
    public void OnlyTheBlocksThatSuspendAreCarried()
    {
        var snapshot = LockdownBackupPlan.Snapshot(
            Inputs(blocked: ["com.example.game", "com.google.android.youtube", "com.storyworthtelling.pulp"]), Now);

        Assert.Equal(["com.example.game"], snapshot.SuspendedApps);
    }

    [Fact]
    public void TheRatingBookIsCarriedAsItsOwnCodecWroteIt()
    {
        var book = RatingBook.Empty.Record("com.example.game", 7,
            new PlayLookup(RatingLookupOutcome.Rated, ContentRating.Mature, "Action"), Now);

        var snapshot = LockdownBackupPlan.Snapshot(Inputs(ratings: book), Now);
        var back = RatingBookCodec.Decode(snapshot.PlayRatings!.Value.GetRawText());

        Assert.Equal(ContentRating.Mature, back.RatingOf("com.example.game"));
    }

    [Fact]
    public void ADifferentLockdownIsDue()
    {
        var settled = LockdownSnapshotCodec.Fingerprint(LockdownBackupPlan.Snapshot(Inputs(), Now));
        var changed = LockdownBackupPlan.Snapshot(Inputs(blocked: ["com.example.video"]), Now.AddMinutes(5));

        Assert.True(LockdownBackupPlan.Due(changed, settled));
    }

    [Fact]
    public void TheSameLockdownLaterIsNotDue()
    {
        var settled = LockdownSnapshotCodec.Fingerprint(LockdownBackupPlan.Snapshot(Inputs(), Now));

        Assert.False(LockdownBackupPlan.Due(LockdownBackupPlan.Snapshot(Inputs(), Now.AddHours(1)), settled));
    }

    [Fact]
    public void NothingSettledYetIsDue()
    {
        Assert.True(LockdownBackupPlan.Due(LockdownBackupPlan.Snapshot(Inputs(), Now), lastSettledFingerprint: null));
    }
}
