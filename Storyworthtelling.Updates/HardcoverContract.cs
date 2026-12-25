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
        ["is_owner", "admin_active", "admin_until", "vault_kept", "file_read", "suspended", "hotspot_reason", "policy_refusals"];
}
