namespace Storyworthtelling.Updates;

/// <summary>
/// The names both ends of a Hardcover contract compile (Hardcover/HARDCOVER-PLAN.md §3). Every head already
/// references this library, so a caller and Hardcover cannot spell a component two ways. Each is a registered
/// name: Hardcover's classes declare them as their <c>Name</c>, so a moved C# class leaves the contract alone.
/// </summary>
public static class HardcoverContract
{
    public const string Package = SuiteApps.HardcoverPackage;

    /// <summary>The integer version every Hardcover broadcast carries; a receiver refuses a newer one.</summary>
    public const string VersionExtra = "v";

    public const int Version = 1;

    /// <summary>The device admin receiver ownership is transferred to. It declares transfer support.</summary>
    public const string AdminReceiver = Package + ".HardcoverAdminReceiver";

    /// <summary>Admin mode's screen, opened from Flyleaf's Settings (H30) and from nowhere else.</summary>
    public const string AdminActivity = Package + ".AdminActivity";

    /// <summary>Only a holder may open <see cref="AdminActivity"/>: Flyleaf.</summary>
    public const string OpenAdminPermission = Package + ".OPEN_ADMIN";

    /// <summary>The restricted browser, pinned as the web handler once Hardcover is the device owner (release 3).</summary>
    public const string BrowserActivity = Package + ".RestrictedBrowserActivity";

    /// <summary>Flyleaf hands Hardcover the vault passphrase once (H25): explicit component, signature permission.</summary>
    public const string VaultHandoverReceiver = Package + ".VaultHandoverReceiver";

    public const string VaultHandoverAction = Package + ".action.VAULT_HANDOVER";

    public const string VaultHandoverPermission = Package + ".RECEIVE_VAULT_HANDOVER";

    /// <summary>The passphrase itself. Never logged, by either end.</summary>
    public const string PassphraseExtra = "passphrase";

    /// <summary>The ordered broadcast's result once Hardcover has kept the passphrase (Activity.RESULT_OK).</summary>
    public const int ResultKept = -1;

    /// <summary>Anything else: refused, or not heard. Also the initial code, so silence reads as this.</summary>
    public const int ResultRefused = 0;

    /// <summary>Hardcover's read-only state, for Flyleaf, Post and Plate.</summary>
    public const string StateAuthority = Package + ".state";

    public const string ReadStatePermission = Package + ".READ_STATE";

    /// <summary>
    /// The one row's columns. <c>vault_kept</c> and <c>file_read</c> are what release 3's transfer waits for;
    /// <c>suspended</c> is package names joined by commas; <c>hotspot_reason</c> is words; times are Unix
    /// milliseconds. No paths and no ids beyond package names.
    /// </summary>
    public static IReadOnlyList<string> StateColumns { get; } =
        ["is_owner", "admin_active", "admin_until", "vault_kept", "file_read", "suspended", "hotspot_reason", "policy_refusals",
            "release"];

    /// <summary>
    /// The release Hardcover runs, answered in the <c>release</c> column. Release 2 answers no such column, which is
    /// how Flyleaf knows not to hand it the lockdown (<see cref="OwnershipTransfer"/>).
    /// </summary>
    public const int Release = 3;

    /// <summary>
    /// Flyleaf's Unshelf card asks Hardcover to suspend a book too (H12), and its undo asks to take that back inside
    /// the undo window (H13). Ordered broadcast; the answer is the result code.
    /// </summary>
    public const string SuspendReceiver = Package + ".SuspendReceiver";

    public const string SuspendAction = Package + ".action.SUSPEND";

    public const string RequestSuspendPermission = Package + ".REQUEST_SUSPEND";

    /// <summary>The package to suspend, or to let go of when <see cref="UndoExtra"/> is true.</summary>
    public const string PackageExtra = "package";

    public const string UndoExtra = "undo";

    public const int SuspendKept = -1;

    public const int SuspendRefused = 0;

    public const int SuspendNotOwner = 2;

    /// <summary>
    /// A ringing call (H16, §6.5): Flyleaf lost the device owner's background-start exemption, so it hands Hardcover a
    /// PendingIntent for its answer screen, and Hardcover sends it with its own exemption.
    /// </summary>
    public const string RingReceiver = Package + ".RingReceiver";

    public const string RingAction = Package + ".action.RELAY_RING";

    public const string RelayRingPermission = Package + ".RELAY_RING";

    /// <summary>The answer screen's PendingIntent, built by Flyleaf.</summary>
    public const string RingExtra = "ring";

    /// <summary>
    /// What Flyleaf, always running as the home, tells Hardcover, which runs only when woken: that something the
    /// policy reads has changed (an install, Wi-Fi, the screen coming back), and what the shelf has hidden for now
    /// (Lapses), whose suspend is the lockdown's. Explicit broadcasts under one signature permission.
    /// </summary>
    public const string ShelfNewsReceiver = Package + ".ShelfNewsReceiver";

    public const string ShelfNewsPermission = Package + ".RECEIVE_SHELF_NEWS";

    /// <summary>Something the policy reads changed: apply it again.</summary>
    public const string PolicyNudgeAction = Package + ".action.POLICY_NUDGE";

    /// <summary>The shelf's whole hidden-for-now list, packages and until when.</summary>
    public const string HiddenForNowAction = Package + ".action.HIDDEN_FOR_NOW";

    /// <summary>Flyleaf's home came to the front: Home pressed, which ends a locked session.</summary>
    public const string HomeAction = Package + ".action.HOME";

    /// <summary>A reading of a watched app's media session (Pulp's playback-session codec text), for a locked session.</summary>
    public const string ReadingAction = Package + ".action.READING";

    public const string ReadingExtra = "session";

    /// <summary>Package names, and beside each (same order) the Unix milliseconds it is hidden until.</summary>
    public const string PackagesExtra = "packages";

    public const string UntilExtra = "until";

    /// <summary>
    /// Pulp's hand-offs, which Pulp still sends to Flyleaf and Flyleaf forwards here once Hardcover is the owner
    /// (ruling H52). Same actions and permissions as Flyleaf's; only the receiver moves.
    /// </summary>
    public const string LockedOpenReceiver = Package + ".LockedOpenReceiver";

    public const string HiddenAppsReceiver = Package + ".HiddenAppsReceiver";

    public const string TimedReleaseReceiver = Package + ".TimedReleaseReceiver";
}
