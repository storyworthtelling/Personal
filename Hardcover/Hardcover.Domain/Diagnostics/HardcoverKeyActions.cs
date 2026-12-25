namespace Hardcover.Domain.Diagnostics;

/// <summary>
/// Hardcover's key actions (LOG-LOOP-PLAN.md §4.1, H39): the taps that start background work, declared to the tap
/// watch so they are never judged dead and their failure or silence is logged. Wire names in the logs, listed by
/// <c>KeyActionsDeclaredTests</c>, so a new one is a deliberate edit. Release 2's screens are read-only, so these
/// are the ones it has; the Admin acts (unlock, approve, unsuspend, sign-in sites, reset protection) arrive with
/// the active Admin screen in release 3.
/// </summary>
public static class HardcoverKeyActions
{
    /// <summary>Diagnostics: Send logs now.</summary>
    public const string SendLogsNow = "hardcover.send-logs-now";

    /// <summary>Admin: Sign in to Google, for Drive.</summary>
    public const string SignIn = "hardcover.sign-in";

    /// <summary>Admin: Read the lockdown file now.</summary>
    public const string ReadLockdown = "hardcover.read-lockdown";

    public static IReadOnlyList<string> All { get; } = [SendLogsNow, SignIn, ReadLockdown];
}
