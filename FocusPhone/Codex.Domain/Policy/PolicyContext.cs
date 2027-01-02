namespace Codex.Domain.Policy;

/// <summary>
/// Everything the policy plan depends on, gathered by the Android layer:
/// which packages we ship, which look like browsers or launchers, and the
/// persistent blocklist.
/// </summary>
public record PolicyContext(
    IReadOnlySet<string> OwnPackages,
    IReadOnlySet<string> BrowserPackages,
    IReadOnlySet<string> OtherHomePackages,
    bool DebuggingLockedDown,
    // The never-visible categories (games / social / dating / gambling / short-form), hard-suspended
    // and not reversible in Admin — computed by the head via HardBlock.Detect over installed apps.
    IReadOnlySet<string> NeverVisiblePackages,
    // Whether the owner's 6-hour-delayed Admin session (UnlockStateMachine.UnlockState.AdminActive)
    // is currently open. The login browser (see LoginBrowserPackage below) is gated on this rather
    // than kept always-runnable: an allowlisted app reaching Chrome for an ordinary in-app link
    // (Maps opening a business's website, say) is free general browsing, not a sign-in, and the
    // fix is to make Chrome unavailable outside the owner-initiated Admin window entirely.
    bool AdminModeActive,
    // The package that runs the swipe-up gesture and recents (SystemRecents). It is usually also an
    // "other home", but it must stay runnable or leaving an app opens the suspension dialog instead
    // of Flyleaf. Null when the platform names none.
    string? SystemRecentsPackage = null,
    // Every account type the device knows, with the package that registers it (AccountLock).
    IReadOnlyCollection<AccountAuthenticator>? Authenticators = null,
    // The streaming services a timed release has lifted for the title now playing (TimedReleases). A
    // release takes its package out of the hard suspension for the window only; the next pass after it
    // closes suspends it again.
    IReadOnlySet<string>? TimedReleasedPackages = null,
    // Every package the owner has blocked from the shelf, as Flyleaf remembers them (BlocklistStore). It is
    // keyed on the package name, so it still names an app that is uninstalled and installed again. A block
    // is a true block, suspended by the plan, for any app that is not Google's or the owner's own
    // (HardBlock.OwnerBlocks); for those two it stays a shelf-only hide that leaves background work running.
    IReadOnlySet<string>? BlockedPackages = null,
    // Whether the hotspot may be used right now (HotspotGate: Wi-Fi on and no safe network found). Closed by
    // default, so a context built without an answer restricts the hotspot rather than freeing it; the head
    // always supplies the gate's own verdict.
    bool HotspotOpen = false,
    // Apps the approved-apps rule holds back (AppAllowlist.Unapproved): installed, not the system's or the
    // owner's, and either not yet approved in Admin mode or not from Play. Suspended like a never-visible
    // app, but Admin mode releases one by approving it.
    IReadOnlySet<string>? UnapprovedPackages = null,
    // The sign-in sites the owner added in Admin mode (SignInSites): a bank's own sign-in page, say, which
    // Plaid sends Chrome to. Kept on the phone, never in code, since which banks the household uses is not
    // the public repository's to say.
    IReadOnlyList<string>? SignInSites = null,
    // The apps hidden for now for being opened and closed within ten seconds (HiddenForNow.Blocked), suspended
    // until they are back. Admin mode doesn't release one; Settings does, after five minutes.
    IReadOnlySet<string>? HiddenForNowPackages = null)
{
    // Every first-party app the owner ships lives under this namespace. Anything
    // matching it is known-good: the categorizer clears it outright so a
    // sideloaded reinstall — which always reports an Unknown Play rating — can
    // never re-quarantine it. An explicit block still wins and stays reversible
    // from admin mode. The trailing dot keeps look-alike namespaces out.
    public const string OwnerPackagePrefix = "com.storyworthtelling.";

    public const string LauncherPackage = "com.storyworthtelling.focusphone.launcher";
    // Hardcover, the device owner from release 3. It has no launcher entry, so the plan names it runnable or a
    // suspension from an earlier pass would never be lifted. Held equal to SuiteApps.HardcoverPackage.
    public const string HardcoverPackage = "com.storyworthtelling.hardcover";
    public const string CommunicationPackage = "com.storyworthtelling.focusphone.communication";
    // Frozen: the head is renamed to Plate IN PLACE, so the package id never moves.
    public const string PlatePackage = "com.storyworthtelling.focusphone.camera";
    public const string AudioPackage = "com.storyworthtelling.focusphone.audio";

    // Foreword, the morning hub. It is a sibling repo app rather than a FocusPhone head, so it
    // carries no "focusphone" segment — and it still says "dailyloader" because renaming a package
    // presents the app to the update channel as something new. It is named here because the shelf
    // draws it: without an entry it fell back to the launcher icon, which Android masks round.
    public const string ForewordPackage = "com.storyworthtelling.dailyloader";

    // Index, the household money app (the former Ledger, renamed in place: it keeps the
    // "com.storyworthtelling.ledger" id so a phone upgrades it rather than installing a second app).
    // Like Foreword it is a sibling repo app rather than a FocusPhone head. It is named here because
    // the shelf draws it cover-out; the sibling-book test itself is the owner prefix above, which
    // already covers it.
    public const string IndexPackage = "com.storyworthtelling.ledger";

    // Folio, the manuscript-review app. Its package still says "storyboarder" — Canonizer's id,
    // kept so installed copies upgrade in place. Named here because the shelf draws it cover-out.
    public const string FolioPackage = "com.storyworthtelling.storyboarder";

    // Pulp, the household's TV and film guide (P12). Frozen from its first build (PulpIdentity in
    // Pulp.Domain holds the same value). Named here because the shelf draws it cover-out.
    public const string PulpPackage = "com.storyworthtelling.pulp";

    // Constitution, the household's constitution app. Frozen from its first build
    // (ConstitutionIdentity in Constitution.Domain holds the same value). A sibling repo app, so the
    // owner prefix above is what clears it; named here so the shelf can recognise it.
    public const string ConstitutionPackage = "com.storyworthtelling.constitution";

    // Binding, the home app that replaces Google Home. Frozen from its first build (BindingIdentity in Binding.Domain
    // holds the same value). The owner prefix is what clears it; named here so the shelf can bind it.
    public const string BindingPackage = "com.storyworthtelling.binding";

    public const string PlayStorePackage = "com.android.vending";

    // A protected system package: DevicePolicyManager.SetPackagesSuspended refuses to suspend
    // it and reports the attempt as a failure every single policy pass. It can surface in the
    // browser/home-resolving package queries on some OEM builds (e.g. a Settings deep-link
    // handler), so it is excluded from the suspend candidate set the same way the Play Store
    // is, rather than logging the same permanent, expected failure forever.
    public const string SettingsPackage = "com.android.settings";

    // Google Drive. Not first-party and not allowlisted for the owner to browse — it is here
    // only as a share target: Plate hands a finished scan to it rather than acquiring a Drive
    // API client and a write scope of its own.
    public const string DrivePackage = "com.google.android.apps.docs";

    // Google Photos, here only as a share target: Post hands it a picture or clip from a text to keep (owner's
    // request, Dec 2026).
    public const string PhotosPackage = "com.google.android.apps.photos";

    // The two hard-restricted permissions the Communication app needs to read
    // the system text and call-log stores. These are the canonical Android
    // permission strings (matching Android.Manifest.Permission.ReadSms /
    // ReadCallLog), kept here so the platform-agnostic Domain can name them in
    // the policy plan without an Android reference.
    public const string ReadSmsPermission = "android.permission.READ_SMS";
    public const string ReadCallLogPermission = "android.permission.READ_CALL_LOG";

    // Write permissions the unified inbox needs to delete a call/voicemail from
    // the call log and to save/link an unknown sender into Contacts. WRITE_CALL_LOG
    // is hard-restricted (whitelisted like READ_CALL_LOG); WRITE_CONTACTS is a
    // normal dangerous permission the device owner can grant outright.
    public const string WriteCallLogPermission = "android.permission.WRITE_CALL_LOG";
    public const string WriteContactsPermission = "android.permission.WRITE_CONTACTS";

    // This phone's own number, which Post leaves out of a group MMS's members (and its
    // replies). Android refuses the read without it, default SMS app or not.
    public const string ReadPhoneNumbersPermission = "android.permission.READ_PHONE_NUMBERS";

    // What lets Post hear that a call ended (ACTION_PHONE_STATE_CHANGED, which the platform delivers only to an app holding
    // it), so it can offer a note on the call (P14 B7). A runtime permission the device owner grants outright.
    public const string ReadPhoneStatePermission = "android.permission.READ_PHONE_STATE";

    // A plain text through the phone when the Messages bridge is down. Google Messages holds
    // the texting role now, and the permissions that role carried no longer come with it, so
    // the device owner grants this one outright (hard-restricted like READ_SMS).
    public const string SendSmsPermission = "android.permission.SEND_SMS";

    public static readonly IReadOnlySet<string> FocusPhonePackages = new HashSet<string>
    {
        LauncherPackage,
        CommunicationPackage,
        PlatePackage,
        AudioPackage,
    };

    // Third-party apps the owner keeps through the cutover. None is first-party,
    // so the fail-closed categorizer would quarantine them and the policy plan
    // would suspend the ones that look like browsers — leaving the owner staring
    // at the managed-device "access denied by your workplace" wall. Each is
    // cleared by the categorizer and explicitly kept runnable by the policy plan.
    // (Package ids: GitHub, Gemini — still the Bard id — Google Maps, reMarkable, Google Keep, SeatGeek.)
    public const string GitHubPackage = "com.github.android";
    public const string GeminiPackage = "com.google.android.apps.bard";
    public const string MapsPackage = "com.google.android.apps.maps";
    public const string RemarkablePackage = "com.remarkable.mobile";
    // Google Keep: the grocery list is shared to it from Constitution, so it has to run on the locked
    // phone for "Send to Keep" to open anything (Constitution C-10.1.4).
    public const string KeepPackage = "com.google.android.keep";
    // SeatGeek: an ordinary Play app (Events, rated Everyone) that stayed suspended after it was approved, so the
    // owner keeps it out of every filter by name (owner's ruling, Jan 2027).
    public const string SeatGeekPackage = "com.seatgeek.android";

    public static readonly IReadOnlySet<string> AllowlistedPackages = new HashSet<string>
    {
        GitHubPackage,
        GeminiPackage,
        MapsPackage,
        RemarkablePackage,
        KeepPackage,
        SeatGeekPackage,
    };

    // The system browser. Made runnable for ONE reason: those allowlisted apps sign in through an
    // OAuth Chrome Custom Tab, which a locked same-domain WebView cannot carry (the flow redirects
    // across domains). It is never surfaced in the launcher tray (the tray filters out browsers) and
    // never becomes the default web handler — RestrictedBrowserActivity stays pinned for ordinary
    // links. That alone is not enough to keep it sign-in-only, though: once un-suspended, an
    // allowlisted app can launch a Custom Tab pointed at any URL, not just its auth host (this is how
    // Maps was observed opening arbitrary business-website links in full, unrestricted Chrome). So
    // PolicyPlanBuilder only un-suspends it while PolicyContext.AdminModeActive is true — the owner's
    // deliberate, time-boxed Admin session — rather than for the lifetime of the allowlisted apps.
    public const string LoginBrowserPackage = "com.android.chrome";

    public static readonly IReadOnlySet<string> LoginBrowserPackages = new HashSet<string>
    {
        LoginBrowserPackage,
    };

    // Chrome's enterprise URL filter, pushed as a managed configuration so the
    // login browser is not an open door. Everything is blocked (URLBlocklist =
    // "*") except these identity-provider hosts, which is what closes the two
    // escape paths a bare un-suspend leaves open: the Custom Tab's "Open in
    // Chrome" overflow item drops into full Chrome, and links on a sign-in page
    // would otherwise reach the open web — both now land on Chrome's
    // "blocked by your administrator" page. The filter matches a host and its
    // subdomains. This is the one part likely to need on-device tuning: too tight
    // and a provider's consent screen fails to load (add its asset host); the
    // trade-off is kept deliberately narrow (no bare google.com) so search and
    // general browsing stay closed.
    public static readonly IReadOnlyList<string> LoginBrowserUrlAllowlist =
    [
        // Google account consent (covers Gemini and Maps sign-in) + its assets.
        "accounts.google.com",
        "accounts.youtube.com",
        "gstatic.com",
        "googleusercontent.com",
        // GitHub OAuth + its asset and avatar hosts.
        "github.com",
        "githubassets.com",
        "githubusercontent.com",
        // reMarkable account.
        "remarkable.com",
        // Plaid Hosted Link (Index's bank connection) — hosted.plaid.com serves the page and
        // cdn.plaid.com its assets. Without this, Admin-mode Chrome's URLBlocklist "*" refuses the
        // very first hop, before any bank page. The banks' own sign-in hosts are never listed here: which
        // banks the household uses is not the public repository's to say, so the owner adds them on the
        // phone in Admin mode (SignInSites).
        "plaid.com",
        // Human checks. A bank, or Plaid itself for a bank it signs into directly, may ask "are you a
        // person?" before the sign-in goes through, and the check is served by a captcha provider, not
        // by the bank. reCAPTCHA (its scripts also come from gstatic.com, above) is limited to its own
        // path so the rest of google.com, search included, stays blocked.
        "google.com/recaptcha",
        "recaptcha.net",
        "hcaptcha.com",
        "challenges.cloudflare.com",
        "arkoselabs.com",
        "funcaptcha.com",
        // TIDAL sign-in. login.tidal.com is the page the owner types a password into;
        // auth.tidal.com issues the tokens. Score has to use this browser flow because
        // TIDAL reserves its device-code flow for its own apps.
        "tidal.com",
        // ...and the redirect back to Score once it has. The filter applies to every scheme,
        // so under URLBlocklist "*" a successful sign-in would otherwise end on Chrome's
        // "blocked by your administrator" page instead of in Score. Must match
        // TidalSignIn.RedirectUri's scheme (guarded in TidalSignInReachabilityTests).
        "com.storyworthtelling.focusphone.audio://*",
    ];
}
