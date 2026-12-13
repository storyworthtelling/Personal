using Android.Content;
using Codex.Domain.Apps;

namespace Flyleaf;

/// <summary>
/// Persists the categorizer's block/allow lists in this app's preferences.
/// The DPC cannot be uninstalled, so a block here outlives any reinstall of
/// the blocked package.
/// </summary>
public class BlocklistStore
{
    private const string PreferencesName = "blocklist";
    private const string BlockedKey = "blockedPackages";
    private const string AllowedKey = "allowedPackages";
    private const string DebuggingLockedDownKey = "debuggingLockedDown";

    private readonly ISharedPreferences preferences;

    public BlocklistStore(Context context)
    {
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
    }

    public CategorizerData Load() => new(
        preferences.GetStringSet(BlockedKey, [])!.ToList(),
        preferences.GetStringSet(AllowedKey, [])!.ToList());

    public void Save(CategorizerData data)
    {
        preferences.Edit()!
            .PutStringSet(BlockedKey, data.BlockedPackages.ToList())!
            .PutStringSet(AllowedKey, data.AllowedPackages.ToList())!
            .Apply();
    }

    // Numeric Google account ids that must sign in after any factory reset (FactoryResetGuard).
    public IReadOnlyList<string> ResetProtectionAccounts
    {
        get => preferences.GetStringSet("resetProtectionAccounts", [])!.ToList();
        set => preferences.Edit()!.PutStringSet("resetProtectionAccounts", value.ToList())!.Apply();
    }

    // The sign-in sites the owner added to Admin-mode Chrome's allowlist (SignInSites). On the phone only:
    // which banks the household uses is never in the repository.
    public IReadOnlyList<string> SignInSites
    {
        get => preferences.GetStringSet("signInSites", [])!.ToList();
        set => preferences.Edit()!.PutStringSet("signInSites", value.ToList())!.Apply();
    }

    public bool DebuggingLockedDown
    {
        get => preferences.GetBoolean(DebuggingLockedDownKey, false);
        set => preferences.Edit()!.PutBoolean(DebuggingLockedDownKey, value)!.Apply();
    }
}
