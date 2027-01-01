namespace Hardcover.Domain.Diagnostics;

/// <summary>
/// Hardcover's key actions (LOG-LOOP-PLAN.md §4.1, H39): the taps that start background work, declared to the tap
/// watch so they are never judged dead and their failure or silence is logged. Wire names in the logs, listed by
/// <c>KeyActionsDeclaredTests</c>, so a new one is a deliberate edit. Release 3 adds the Admin acts with the active
/// Admin screen.
/// </summary>
public static class HardcoverKeyActions
{
    /// <summary>Diagnostics: Send logs now.</summary>
    public const string SendLogsNow = "hardcover.send-logs-now";

    /// <summary>Admin: Sign in to Google, for Drive.</summary>
    public const string SignIn = "hardcover.sign-in";

    /// <summary>Admin: Read the lockdown file now.</summary>
    public const string ReadLockdown = "hardcover.read-lockdown";

    /// <summary>Admin: Ask for admin mode (starts the delay).</summary>
    public const string AdminUnlock = "hardcover.admin-unlock";

    /// <summary>Admin: Enter admin mode once the delay has run.</summary>
    public const string AdminEnter = "hardcover.admin-enter";

    /// <summary>Admin: Re-lock now.</summary>
    public const string Relock = "hardcover.relock";

    /// <summary>Admin: approve an app from Play.</summary>
    public const string ApproveApp = "hardcover.approve-app";

    /// <summary>Admin: let an app the owner suspended run again.</summary>
    public const string Unsuspend = "hardcover.unsuspend";

    /// <summary>Admin: Chrome's sign-in sites.</summary>
    public const string SignInSites = "hardcover.sign-in-sites";

    /// <summary>Admin: the reset-protection account.</summary>
    public const string ResetProtection = "hardcover.reset-protection";

    /// <summary>Admin: export the policy log.</summary>
    public const string ExportLog = "hardcover.export-log";

    /// <summary>Admin: install an APK from Downloads.</summary>
    public const string InstallApk = "hardcover.install-apk";

    public static IReadOnlyList<string> All { get; } =
    [
        SendLogsNow, SignIn, ReadLockdown, AdminUnlock, AdminEnter, Relock, ApproveApp, Unsuspend, SignInSites,
        ResetProtection, ExportLog, InstallApk,
    ];
}
