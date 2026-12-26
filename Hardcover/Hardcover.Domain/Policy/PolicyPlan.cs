namespace Hardcover.Domain.Policy;

public record PolicyPlan(
    IReadOnlySet<string> UserRestrictions,
    IReadOnlySet<string> SuspendedPackages,
    // Packages to show again with DevicePolicyManager.setApplicationHidden(false). A hide is stored
    // on the device and outlives the build that set it, so a package an earlier build hid has to be
    // released by an explicit, repeated instruction. A hidden package also reads as "not installed",
    // so this is applied without the usual installed check.
    IReadOnlySet<string> UnhiddenPackages,
    IReadOnlySet<string> RunnablePackages,
    IReadOnlyList<PermissionGrant> PermissionGrants,
    bool EnforceAutoTime,
    string PrivateDnsHost,
    bool DisableStatusBar,
    LoginBrowserPolicy LoginBrowser,
    // Whether the restricted browser says it has Custom Tabs, so an app's sign-in opens there rather than in Chrome.
    // Not in an Admin session: Chrome is runnable then, and reaches the sign-ins that refuse a web view.
    bool OffersCustomTabs,
    // Account types locked one by one (setAccountManagementDisabled). Always empty here: Hardcover has no exception
    // to the device-wide no_modify_accounts restriction (owner's ruling, Dec 2026), and the head unlocks every type
    // the device knows that is not listed, so a type Flyleaf's Cigna exception locked is released on the first pass.
    IReadOnlySet<string> LockedAccountTypes,
    // H20: the packages DevicePolicyManager.setUninstallBlocked holds, Hardcover and Flyleaf.
    IReadOnlySet<string> UninstallBlocked,
    // H17: the package whose home activity is pinned as the persistent home (the head resolves its activity), and
    // the registered name of the activity pinned as the web handler.
    string PinnedHomePackage,
    string PinnedWebHandler);

/// <summary>
/// Chrome's managed configuration for the login browser. Incognito is always disabled. When
/// <see cref="BlockNonAllowlisted"/> is true, every URL except <see cref="AllowedUrlPatterns"/>
/// is blocked. PolicyPlanBuilder sets it to match <c>PolicyContext.AdminModeActive</c>: Chrome is
/// suspended entirely outside an Admin session, so the flag has no effect then; while Admin mode is
/// open — the one window Chrome is un-suspended for OAuth Custom Tabs — this locks it to the
/// identity-provider hosts so it stays a sign-in surface rather than becoming free general browsing.
/// </summary>
public record LoginBrowserPolicy(
    string Package, IReadOnlyList<string> AllowedUrlPatterns, bool BlockNonAllowlisted);
