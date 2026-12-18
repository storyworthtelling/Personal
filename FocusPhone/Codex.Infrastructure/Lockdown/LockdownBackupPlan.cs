using System.Text.Json;
using Codex.Domain.Apps;
using Codex.Domain.Policy;
using Codex.Infrastructure.Apps;
using Storyworthtelling.Lockdown;

namespace Codex.Infrastructure.Lockdown;

/// <summary>What Flyleaf's stores hold that the lockdown needs, read on the phone and handed to the plan.</summary>
public sealed record LockdownInputs(
    TimeSpan? UnlockDelay,
    bool DebuggingLockedDown,
    bool ApprovedAppsSeeded,
    IEnumerable<string> ApprovedApps,
    IEnumerable<string> BlockedPackages,
    IEnumerable<string> SignInSites,
    IEnumerable<string> ResetProtectionAccounts,
    RatingBook Ratings);

/// <summary>
/// Release 1 of the Hardcover move: what Flyleaf backs up to the sealed lockdown file, and when. Every pass of the
/// policy builds the snapshot; it is sent only when it differs from the last one Drive confirmed, so an unchanged
/// lockdown costs one fingerprint and no network.
/// </summary>
public static class LockdownBackupPlan
{
    public static LockdownSnapshot Snapshot(LockdownInputs inputs, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return new LockdownSnapshot
        {
            WrittenAtUtc = now,
            UnlockDelay = inputs.UnlockDelay,
            DebuggingLockedDown = inputs.DebuggingLockedDown,
            ApprovedAppsSeeded = inputs.ApprovedAppsSeeded,
            ApprovedApps = inputs.ApprovedApps.ToList(),
            // A blocked Google or suite app is a shelf hide, not a suspension: only the true blocks cross.
            SuspendedApps = HardBlock.OwnerBlocks(inputs.BlockedPackages).ToList(),
            SignInSites = inputs.SignInSites.ToList(),
            ResetProtectionAccounts = inputs.ResetProtectionAccounts.ToList(),
            PlayRatings = JsonDocument.Parse(RatingBookCodec.Encode(inputs.Ratings)).RootElement.Clone(),
        };
    }

    /// <summary>Whether the snapshot still has to reach Drive: anything other than what Drive last confirmed.</summary>
    public static bool Due(LockdownSnapshot snapshot, string? lastSettledFingerprint) =>
        LockdownSnapshotCodec.Fingerprint(snapshot) != lastSettledFingerprint;
}
