using System.Text.Json;
using Hardcover.Domain.Policy;
using Storyworthtelling.Lockdown;

namespace Hardcover.Infrastructure.Lockdown;

/// <summary>
/// Every change an Admin act makes to the lockdown Hardcover holds (release 3). Each returns a new copy stamped with
/// the time, so it is newer than Drive's until the next write (<see cref="LockdownChoice"/> keeps the newer). Lists
/// are kept sorted and without repeats, the shape the codec writes.
/// </summary>
public static class LockdownEdits
{
    public static LockdownSnapshot Approve(LockdownSnapshot snapshot, string package, DateTimeOffset now) =>
        snapshot with { ApprovedApps = With(snapshot.ApprovedApps, package), WrittenAtUtc = now };

    /// <summary>Google's and the suite's own apps are never suspended, whoever asks (<see cref="HardBlock.OwnerBlocks"/>).</summary>
    public static LockdownSnapshot Suspend(LockdownSnapshot snapshot, string package, DateTimeOffset now) =>
        HardBlock.IsFirstParty(package)
            ? snapshot
            : snapshot with { SuspendedApps = With(snapshot.SuspendedApps, package), WrittenAtUtc = now };

    public static LockdownSnapshot Unsuspend(LockdownSnapshot snapshot, string package, DateTimeOffset now) =>
        snapshot with { SuspendedApps = Sorted(snapshot.SuspendedApps.Where(p => p != package)), WrittenAtUtc = now };

    public static LockdownSnapshot SignInSites(LockdownSnapshot snapshot, IEnumerable<string> sites, DateTimeOffset now) =>
        snapshot with { SignInSites = Sorted(sites), WrittenAtUtc = now };

    public static LockdownSnapshot ResetProtection(LockdownSnapshot snapshot, IEnumerable<string> accounts, DateTimeOffset now) =>
        snapshot with { ResetProtectionAccounts = Sorted(accounts), WrittenAtUtc = now };

    public static LockdownSnapshot UnlockDelay(LockdownSnapshot snapshot, TimeSpan delay, DateTimeOffset now) =>
        snapshot with { UnlockDelay = delay, WrittenAtUtc = now };

    public static LockdownSnapshot LockDebugging(LockdownSnapshot snapshot, DateTimeOffset now) =>
        snapshot with { DebuggingLockedDown = true, WrittenAtUtc = now };

    /// <summary>The rating book exactly as its own codec wrote it.</summary>
    public static LockdownSnapshot Ratings(LockdownSnapshot snapshot, string ratingBookJson, DateTimeOffset now)
    {
        using var document = JsonDocument.Parse(ratingBookJson);
        return snapshot with { PlayRatings = document.RootElement.Clone(), WrittenAtUtc = now };
    }

    private static IReadOnlyList<string> With(IEnumerable<string> list, string item) => Sorted(list.Append(item));

    private static IReadOnlyList<string> Sorted(IEnumerable<string> list) =>
        list.Where(item => !string.IsNullOrWhiteSpace(item)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
}
