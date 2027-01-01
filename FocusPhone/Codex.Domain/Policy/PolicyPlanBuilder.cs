namespace Codex.Domain.Policy;

/// <summary>
/// Composes the full device-owner policy from observed device state. The
/// PolicyManager in the launcher applies the result verbatim; all decisions
/// live here where they can be unit tested.
/// </summary>
public static class PolicyPlanBuilder
{
    // The enforced Private DNS host: CleanBrowsing's family filter, which blocks adult content
    // (and proxies/VPN bypasses) network-wide — the DNS half of the adult/social block.
    public const string FamilyDnsHost = "family-filter-dns.cleanbrowsing.org";

    public static PolicyPlan Build(PolicyContext context)
    {
        // Block escaping the lockdown (safe-boot bypasses the launcher; factory-reset wipes it) and
        // keep time automatic. Uninstalling apps is deliberately NOT restricted.
        var restrictions = new HashSet<string>
        {
            AndroidUserRestrictions.NoSafeBoot,
            AndroidUserRestrictions.NoFactoryReset,
            AndroidUserRestrictions.NoConfigDateTime,
            // A VPN (or an app's own private DNS) carries traffic around the filtering Private DNS below, so no
            // app may start one. The silent update channel is a device-owner install and is not affected by
            // unknown-sources, which stays restricted: the only way an app arrives outside the Play Store is the
            // owner's own signed installer (ApkInstaller checks the package and signature).
            AndroidUserRestrictions.NoConfigVpn,
            AndroidUserRestrictions.NoInstallUnknownSources,
        };
        if (context.DebuggingLockedDown)
        {
            restrictions.Add(AndroidUserRestrictions.NoDebuggingFeatures);
        }

        // The hotspot is available only while Wi-Fi is on and the phone is finding no safe network to join
        // (owner's ruling, Dec 2026; HotspotGate decides). Admin mode does not open it.
        if (!context.HotspotOpen)
        {
            restrictions.Add(AndroidUserRestrictions.NoConfigTethering);
        }

        // Accounts are added and removed only inside the owner's Admin session (owner's ruling, audit W7).
        // A token refresh or a consent screen for an existing account is not a modification, so the apps'
        // sign-ins keep working; adding a new account waits for Admin mode. An app that signs in by adding
        // an account of its own (Cigna) is the exception: AccountLock locks every other type instead.
        var accounts = AccountLock.Decide(context.AdminModeActive, context.Authenticators ?? []);
        if (accounts.RestrictAll)
        {
            restrictions.Add(AndroidUserRestrictions.NoModifyAccounts);
        }

        var suspended = new HashSet<string>(context.BrowserPackages);
        suspended.UnionWith(context.OtherHomePackages);
        // The never-visible categories (games/social/dating/gambling/short-form) are hard-suspended
        // and never released — not by the Admin blocklist, not by the allowlist below.
        suspended.UnionWith(context.NeverVisiblePackages);
        // The owner's manual block is a true block for every app that is not Google's or the owner's own:
        // suspended, so the Play Store's Open button and Gemini's "open" cannot start it either. Flyleaf
        // remembers the block by package name, so an uninstall and reinstall is suspended again on the next
        // pass (PackageWatcher). A blocked Google or suite app stays only off the shelf (ShelfSceneBuilder),
        // so a block never interrupts a background function the owner still relies on. Only Admin mode
        // releases it (UnlockActivity), which removes it from this set.
        // The recents provider is never part of it: suspended, leaving any app would open the suspension dialog.
        var ownerBlocked = HardBlock.OwnerBlocks(context.BlockedPackages ?? new HashSet<string>(StringComparer.Ordinal))
            .Where(package => package != context.SystemRecentsPackage)
            .ToHashSet(StringComparer.Ordinal);
        suspended.UnionWith(ownerBlocked);
        // The approved-apps rule (AppAllowlist): an app the owner has not approved is held until Admin mode approves it.
        suspended.UnionWith(context.UnapprovedPackages ?? new HashSet<string>(StringComparer.Ordinal));
        // An app hidden for now is suspended until it's back (owner's ruling, Dec 2026), so a link, Gemini or the
        // Play Store can't open it either.
        var hiddenForNow = (context.HiddenForNowPackages ?? new HashSet<string>(StringComparer.Ordinal))
            .Where(package => package != context.SystemRecentsPackage)
            .ToHashSet(StringComparer.Ordinal);
        suspended.UnionWith(hiddenForNow);
        // A timed release (a title's window, Entertainment block) lifts the hold on its one service for
        // that window only: it leaves the suspend set here, and the release pass un-suspends it.
        suspended.ExceptWith(context.TimedReleasedPackages ?? new HashSet<string>(StringComparer.Ordinal));
        suspended.ExceptWith(context.OwnPackages);
        // Nothing of the owner's own suite is ever suspended, whatever it registers: Hardcover answers links, so it
        // looks like a browser, and was suspended with the browsers while only the four FocusPhone heads were exempt.
        suspended.RemoveWhere(package => package.StartsWith(PolicyContext.OwnerPackagePrefix, StringComparison.Ordinal));
        // Suspending the Play Store would break background auto-updates, and the owner installs and
        // updates apps from it, so it is neither suspended nor hidden. An earlier build hid it
        // (setApplicationHidden) and that persists on the device, so it is un-hidden on every pass.
        suspended.Remove(PolicyContext.PlayStorePackage);
        var unhidden = new HashSet<string> { PolicyContext.PlayStorePackage };
        // The platform refuses to suspend this one regardless of what the plan asks for; asking
        // anyway just repeats a permanent, expected failure in the policy log every pass.
        suspended.Remove(PolicyContext.SettingsPackage);

        // The cutover allowlist stays runnable: the curated third-party apps
        // (GitHub, Gemini, Maps, reMarkable). Removed from the suspend set here, and
        // carried out as RunnablePackages below so a package already quarantined
        // by the install watcher is actively released on the next policy pass —
        // omitting it from the suspend set alone would not un-suspend it.
        var runnable = new HashSet<string>(PolicyContext.AllowlistedPackages);
        // Hardcover has no launcher entry, so nothing else would lift a suspension an earlier pass left on it.
        runnable.Add(PolicyContext.HardcoverPackage);
        // ...except one the owner has blocked: the allowlist keeps an app from being quarantined by default,
        // it is not a promise against the owner's own explicit block.
        runnable.ExceptWith(ownerBlocked);
        // The login browser is NOT part of that always-on allowlist: keeping it runnable for the
        // lifetime of the allowlisted apps let any of them open Chrome for an ordinary in-app link
        // (Maps opening a business's website), not just an OAuth sign-in. It is un-suspended only
        // while the owner has deliberately opened an Admin session, and stays suspended like every
        // other browser the rest of the time.
        if (context.AdminModeActive)
        {
            runnable.UnionWith(PolicyContext.LoginBrowserPackages);
            runnable.ExceptWith(ownerBlocked);
        }
        // The recents provider (Pixel Launcher on a Pixel) runs the swipe-up gesture and the
        // back-to-home animation even though Flyleaf is the pinned home. Suspended with the other
        // homes, leaving any app showed "blocked by your admin" rather than the shelf. It is kept
        // runnable — Flyleaf stays home through the persistent preferred activity — unless it is a
        // never-visible app, which nothing releases.
        if (context.SystemRecentsPackage is { } recents && !context.NeverVisiblePackages.Contains(recents))
        {
            runnable.Add(recents);
        }
        runnable.ExceptWith(hiddenForNow);
        suspended.ExceptWith(runnable);

        // READ_SMS and READ_CALL_LOG are hard-restricted: the installer only
        // whitelists them (un-restricts), so they still have to be granted. A
        // device-owner grant is the only reliable path — it needs no runtime
        // dialog (unusable on the kiosk), survives a fresh reinstall through the
        // silent-update channel (which arrives whitelisted but not granted), and
        // pins the grant against Android auto-resetting unused-app permissions.
        var permissionGrants = new List<PermissionGrant>
        {
            new(PolicyContext.CommunicationPackage, PolicyContext.ReadSmsPermission),
            new(PolicyContext.CommunicationPackage, PolicyContext.ReadCallLogPermission),
            // Deleting a call/voicemail from the log, and saving/linking a sender
            // into Contacts, are the unified inbox's destructive-CRUD writes.
            new(PolicyContext.CommunicationPackage, PolicyContext.WriteCallLogPermission),
            new(PolicyContext.CommunicationPackage, PolicyContext.WriteContactsPermission),
            new(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneNumbersPermission),
            // Hearing that a call ended, so Post can offer a note on it (P14 B7): without it the broadcast never comes.
            new(PolicyContext.CommunicationPackage, PolicyContext.ReadPhoneStatePermission),
            new(PolicyContext.CommunicationPackage, PolicyContext.SendSmsPermission),
        };

        // Disable the status bar so its swipe-down shade — notifications, quick
        // settings, and the shortcut into system Settings — can't be pulled onto
        // the kiosk. NotificationListenerService still receives notifications
        // (tile tints and message capture are unaffected); only the overlay UI is
        // blocked. Device-owner only, so this takes effect at provisioning.
        return new PolicyPlan(
            restrictions, suspended, unhidden, runnable, permissionGrants,
            EnforceAutoTime: true, FamilyDnsHost, DisableStatusBar: true,
            // Chrome is only ever runnable during an Admin session (above), so the URL lock only
            // ever matters there — but it does matter there: without it, an Admin-mode sign-in
            // Custom Tab could be steered to any site, not just the identity provider. Lock it to
            // LoginBrowserUrlAllowlist whenever Chrome is allowed to run at all.
            LoginBrowser: new LoginBrowserPolicy(
                PolicyContext.LoginBrowserPackage, Codex.Domain.Policy.SignInSites.Allowlist(context.SignInSites),
                BlockNonAllowlisted: context.AdminModeActive),
            OffersCustomTabs: !context.AdminModeActive,
            LockedAccountTypes: accounts.LockedTypes);
    }
}
