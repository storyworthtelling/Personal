namespace Codex.Domain.Diagnostics;

/// <summary>
/// Flyleaf's key actions (LOG-LOOP-PLAN.md §4.1, O10): the taps that start background work, declared to the
/// tap watch so they are never judged dead and their failure or silence is logged. Wire names in the logs,
/// listed by <c>KeyActionsDeclaredTests</c>, so a new one is a deliberate edit.
/// </summary>
public static class FlyleafKeyActions
{
    /// <summary>Settings: Install from GitHub now.</summary>
    public const string InstallFromGitHub = "flyleaf.install-from-github";

    /// <summary>Settings: Install APK from Downloads.</summary>
    public const string InstallApk = "flyleaf.install-apk";

    /// <summary>Unlock: starting or entering an Admin session.</summary>
    public const string AdminUnlock = "flyleaf.admin-unlock";

    /// <summary>A book's action card: Move to shelf.</summary>
    public const string MoveToShelf = "flyleaf.move-to-shelf";

    /// <summary>A book's action card: Feature on home.</summary>
    public const string Feature = "flyleaf.feature";

    /// <summary>A book's action card: Unshelf (was Block, Hardcover plan release 1).</summary>
    public const string Unshelf = "flyleaf.unshelf";

    /// <summary>A book's action card: Unshelf and suspend, asked of Hardcover once it holds the lockdown (H12).</summary>
    public const string SuspendToo = "flyleaf.suspend-too";

    /// <summary>A book's action card: Uninstall, answered by the platform's result.</summary>
    public const string Uninstall = "flyleaf.uninstall";

    /// <summary>Settings: a Wi-Fi, mobile data or Bluetooth toggle.</summary>
    public const string Connectivity = "flyleaf.connectivity";

    /// <summary>Home: Answer the call / Return to the call.</summary>
    public const string AnswerCall = "flyleaf.answer-call";

    /// <summary>The answer screen: Answer.</summary>
    public const string CallAnswer = "flyleaf.call-answer";

    /// <summary>The answer screen: Decline.</summary>
    public const string CallDecline = "flyleaf.call-decline";

    /// <summary>Diagnostics: Send logs now.</summary>
    public const string SendLogsNow = "flyleaf.send-logs-now";

    public static IReadOnlyList<string> All { get; } =
        [InstallFromGitHub, InstallApk, AdminUnlock, MoveToShelf, Feature, Unshelf, SuspendToo, Uninstall, Connectivity, AnswerCall, SendLogsNow];
}
