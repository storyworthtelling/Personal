namespace Storyworthtelling.Lockdown;

/// <summary>
/// The fail-closed rules for the lockdown (Hardcover plan §5.3, H23). When two copies meet, the result leans
/// toward the stricter: the suspend lists are joined, the longer Admin delay wins, debugging once locked stays
/// locked, and everything else (the approved apps, the sign-in sites, the ratings) comes from the newer copy.
/// When nothing can be read, <see cref="Strictest"/> is what the device owner enforces until something can.
/// </summary>
public static class LockdownSnapshots
{
    /// <summary>
    /// Nothing approved and nothing to approve from: seeded, so a pass never approves whatever happens to be
    /// installed. No sign-in sites, debugging locked, the default Admin delay. An Admin session can still approve
    /// apps by hand.
    /// </summary>
    public static LockdownSnapshot Strictest { get; } = new()
    {
        ApprovedAppsSeeded = true,
        DebuggingLockedDown = true,
    };

    /// <summary>The two copies merged toward the stricter; the same answer whichever is passed first.</summary>
    public static LockdownSnapshot Merge(LockdownSnapshot first, LockdownSnapshot second, TimeSpan defaultUnlockDelay)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        var (newer, older) = Order(first, second);

        var delay = Longer(newer.UnlockDelay ?? defaultUnlockDelay, older.UnlockDelay ?? defaultUnlockDelay);
        return newer with
        {
            UnlockDelay = delay,
            DebuggingLockedDown = newer.DebuggingLockedDown || older.DebuggingLockedDown,
            ApprovedAppsSeeded = newer.ApprovedAppsSeeded || older.ApprovedAppsSeeded,
            SuspendedApps = newer.SuspendedApps.Union(older.SuspendedApps, StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).ToList(),
        };
    }

    private static TimeSpan Longer(TimeSpan a, TimeSpan b) => a >= b ? a : b;

    // The newer by when it was written; two written at one moment are ordered by what they say, so the merge never
    // depends on which was passed first.
    private static (LockdownSnapshot Newer, LockdownSnapshot Older) Order(LockdownSnapshot a, LockdownSnapshot b)
    {
        if (a.WrittenAtUtc != b.WrittenAtUtc)
        {
            return a.WrittenAtUtc > b.WrittenAtUtc ? (a, b) : (b, a);
        }
        return string.CompareOrdinal(LockdownSnapshotCodec.Fingerprint(a), LockdownSnapshotCodec.Fingerprint(b)) >= 0
            ? (a, b)
            : (b, a);
    }
}
