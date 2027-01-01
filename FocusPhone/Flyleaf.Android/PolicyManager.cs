using Android;
using Android.App.Admin;
using Android.Content;
using Android.Content.PM;
using Android.Net;
using Android.OS;
using Android.Util;
using Codex.Domain.Apps;
using Codex.Domain.Diagnostics;
using Codex.Domain.Policy;
using Codex.Ui;
using Codex.Domain.Unlock;

namespace Flyleaf;

/// <summary>
/// The single choke point that applies device-owner policy. All decisions are
/// made by the unit-tested PolicyPlanBuilder in Domain; this class only gathers
/// the device facts and applies the resulting plan verbatim.
/// </summary>
public static class PolicyManager
{
    private const string Tag = "FlyleafPolicy";
    private static int saidDormant;

    public static ComponentName AdminComponent(Context context) =>
        new(context, Java.Lang.Class.FromType(typeof(FocusDeviceAdminReceiver)));

    public static bool IsDeviceOwner(Context context)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        return dpm.IsDeviceOwnerApp(context.PackageName);
    }

    public static void ApplyCurrentPolicy(Context context)
    {
        // Once Hardcover holds the lockdown (release 3) Flyleaf only passes on what it heard: Hardcover runs when
        // woken, and Flyleaf, the home, is the one that hears installs, Wi-Fi and the screen (plan §6.3).
        if (!IsDeviceOwner(context) && HardcoverLink.HoldsTheLockdown(context))
        {
            if (Interlocked.Exchange(ref saidDormant, 1) == 0)
            {
                HeadLog.Info(Tag, "POLICY skipped: not owner (Hardcover holds the lockdown)");
            }
            HardcoverLink.Nudge(context);
            return;
        }
        if (!IsDeviceOwner(context))
        {
            HeadLog.Warn(Tag, "Not device owner; policy not applied. This is expected during development.");
            new PolicyAuditStore(context).Record(PolicyEventKind.NotDeviceOwner,
                "Policy not applied: the app isn’t the device owner.");
            return;
        }

        var policyContext = BuildPolicyContext(context);

        Apply(context, PolicyPlanBuilder.Build(policyContext));
        // The owner's choices go to Drive for Hardcover (Hardcover plan, release 1), only when they changed.
        LockdownBackup.AfterPolicyPass(context);
        // A Hardcover the update channel just installed gets the passphrase on the next pass (H25).
        HardcoverHandover.Offer(context);
        // And once Hardcover can hold the lockdown, it is handed over on this pass (plan §6.1, owner's ruling: automatic).
        HardcoverTransfer.AfterPolicyPass(context);
    }

    private static PolicyContext BuildPolicyContext(Context context)
    {
        var store = new BlocklistStore(context);
        // Recomputed live from persisted timestamps (UnlockStateMachine.Touch), same as every other
        // observer of admin state — never cached, so a session that expired since the last policy
        // pass is read as expired here too.
        var adminModeActive = new UnlockStore(context).LoadMachine(new SystemClockAdapter()).CurrentState
            == UnlockState.AdminActive;
        return new PolicyContext(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: QueryBrowserPackages(context),
            OtherHomePackages: QueryOtherHomePackages(context),
            DebuggingLockedDown: store.DebuggingLockedDown,
            NeverVisiblePackages: QueryNeverVisiblePackages(context),
            AdminModeActive: adminModeActive,
            SystemRecentsPackage: QuerySystemRecentsPackage(context),
            Authenticators: QueryAuthenticators(context),
            TimedReleasedPackages: Codex.Domain.Apps.TimedReleases.Active(new TimedReleaseStore(context).Load(), DateTimeOffset.UtcNow),
            BlockedPackages: store.Load().BlockedPackages.ToHashSet(StringComparer.Ordinal),
            // Every pass is a look at the hotspot gate (HotspotWatch keeps its memory between looks).
            HotspotOpen: HotspotWatch.Observe(context).Open,
            UnapprovedPackages: QueryUnapprovedPackages(context),
            SignInSites: store.SignInSites,
            HiddenForNowPackages: HiddenForNowWatch.Blocked(context));
    }

    // The approved-apps rule: what is installed with a launcher entry, where it came from, and what the owner
    // approved. The first pass approves what the phone already has from Play (never a never-visible app), so
    // turning the rule on does not suspend what is already relied on.
    internal static IReadOnlySet<string> QueryUnapprovedPackages(Context context)
    {
        var pm = context.PackageManager!;
        var launcher = new Intent(Intent.ActionMain);
        launcher.AddCategory(Intent.CategoryLauncher);
        var installed = pm.QueryIntentActivities(launcher, PackageInfoFlags.MatchAll)
            .Select(r => r.ActivityInfo!.PackageName!)
            .Distinct()
            .Select(package => new InstalledApp(package, SourceOf(pm, package)))
            .ToList();
        var exempt = installed.Select(a => a.Package).Where(PlayRating.IsExempt).ToHashSet(StringComparer.Ordinal);
        var store = new ApprovedAppsStore(context);
        if (!store.Seeded)
        {
            store.Seed(AppAllowlist.Seed(installed, QueryNeverVisiblePackages(context), exempt));
        }

        return AppAllowlist.Unapproved(installed, store.Load(), exempt);
    }

    internal static InstallSource SourceOf(PackageManager pm, string package)
    {
        try
        {
            var info = pm.GetApplicationInfo(package, PackageManager.ApplicationInfoFlags.Of(0));
            if (info.Flags.HasFlag(ApplicationInfoFlags.System) || info.Flags.HasFlag(ApplicationInfoFlags.UpdatedSystemApp))
            {
                return InstallSource.System;
            }

            var installer = pm.GetInstallSourceInfo(package).InstallingPackageName;
            return installer == PolicyContext.PlayStorePackage ? InstallSource.Play : InstallSource.Other;
        }
        catch (Exception)
        {
            // Not readable: treat it as not from Play, which holds it until the owner looks. Failing open here
            // would let an app through exactly when the check cannot see it.
            return InstallSource.Other;
        }
    }

    // Every account type the device knows and the package registering it, for AccountLock.
    private static IReadOnlyCollection<AccountAuthenticator> QueryAuthenticators(Context context) =>
        Android.Accounts.AccountManager.Get(context)!.GetAuthenticatorTypes()
            .Where(d => !string.IsNullOrEmpty(d.Type) && !string.IsNullOrEmpty(d.PackageName))
            .Select(d => new AccountAuthenticator(d.Type!, d.PackageName!))
            .ToList();

    // Locks each account type the plan names and unlocks every other the device knows, so a type an
    // earlier pass locked is released when the plan drops it (Admin mode, or the exempt app removed).
    private static void ApplyAccountLocks(Context context, DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan, List<PolicyEvent> events)
    {
        foreach (var authenticator in QueryAuthenticators(context).Select(a => a.Type).Distinct())
        {
            try
            {
                dpm.SetAccountManagementDisabled(admin, authenticator, plan.LockedAccountTypes.Contains(authenticator));
            }
            catch (Java.Lang.Exception e)
            {
                HeadLog.Warn(Tag, $"Could not set the account lock on {authenticator}: {DescribeThrowable(e)}");
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t set the account lock on {authenticator}: {DescribeThrowable(e)}"));
            }
        }
    }

    /// <summary>
    /// The packages the plan hard-suspends right now, from the same facts a policy pass reads. A locked
    /// hand-off consults it so that a request can never free what the lockdown suspends (D296).
    /// </summary>
    internal static IReadOnlySet<string> PlannedSuspendedPackages(Context context) =>
        PolicyPlanBuilder.Build(BuildPolicyContext(context)).SuspendedPackages;

    private static void Apply(Context context, PolicyPlan plan)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        var admin = AdminComponent(context);
        var events = new List<PolicyEvent>();

        // Per-type account locks go on before the device-wide restriction can be cleared below, so
        // there is no moment with neither in force.
        ApplyAccountLocks(context, dpm, admin, plan, events);

        foreach (var restriction in plan.UserRestrictions)
        {
            dpm.AddUserRestriction(admin, restriction);
        }

        foreach (var restriction in AndroidUserRestrictions.ToClear(plan.UserRestrictions))
        {
            dpm.ClearUserRestriction(admin, restriction);
        }

        if (plan.EnforceAutoTime)
        {
            dpm.SetAutoTimeEnabled(admin, true);
            dpm.SetAutoTimeZoneEnabled(admin, true);
        }

        // Blocks the swipe-down notification shade and quick settings (and the
        // Settings shortcut inside them). Only the device owner may do this, so
        // it is a no-op until provisioning; the launcher re-applies it every
        // OnCreate so it re-asserts after any transient re-enable.
        if (!dpm.SetStatusBarDisabled(admin, plan.DisableStatusBar))
        {
            HeadLog.Warn(Tag, "Could not disable the status bar; not permitted in the current state.");
            events.Add(Event(PolicyEventKind.ConfigFailed, "Couldn’t disable the status bar (not permitted in the current state)."));
        }

        // The DNS call resolves the host, which the platform refuses on the main thread
        // (NetworkOnMainThreadException) and HomeActivity applies policy from OnCreate, so it runs on
        // its own thread and records its own audit events when it is done.
        var privateDnsContext = context.ApplicationContext ?? context;
        Task.Run(() =>
        {
            try
            {
                var privateDnsEvents = new List<PolicyEvent>();
                ApplyPrivateDns(privateDnsContext, plan, privateDnsEvents);
                if (privateDnsEvents.Count > 0)
                {
                    new PolicyAuditStore(privateDnsContext).Append(privateDnsEvents);
                }
            }
            catch (Exception e)
            {
                HeadLog.Warn(Tag, $"Private DNS pass failed: {Storyworthtelling.Diagnostics.ExceptionShape.Describe(e)}");
            }
        });

        // Show again anything an earlier build hid. Not gated on IsInstalled: a hidden package
        // reports as not installed, which is exactly the state being undone. Harmless when the
        // package is absent or already visible.
        foreach (var package in plan.UnhiddenPackages)
        {
            try
            {
                dpm.SetApplicationHidden(admin, package, false);
            }
            catch (Java.Lang.Exception e)
            {
                HeadLog.Warn(Tag, $"Could not un-hide {package}: {DescribeThrowable(e)}");
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t un-hide {package}: {DescribeThrowable(e)}"));
            }
        }

        var installed = plan.SuspendedPackages
            .Where(p => IsInstalled(context, p))
            .ToArray();
        if (installed.Length > 0)
        {
            var failed = dpm.SetPackagesSuspended(admin, installed, true);
            if (failed is { Length: > 0 })
            {
                HeadLog.Warn(Tag, $"Could not suspend: {string.Join(", ", failed)}");
                events.Add(Event(PolicyEventKind.SuspendFailed, $"Couldn’t suspend: {string.Join(", ", failed)}"));
            }
        }

        // Visibility IS runnability: actively un-suspend EVERY launchable app the plan doesn't
        // suspend (plus the allowlisted login browser, which is hidden and so not launchable) —
        // not merely leave them alone. A prior pass or the install watcher may have quarantined a
        // visible app (this was why Gemini/Messages showed "blocked by your administrator"); nothing
        // else releases it. Only the never-visible set + the owner's blocks stay suspended.
        var release = new HashSet<string>(
            PolicyReconciler.PackagesToRelease(QueryLaunchablePackages(context), plan.SuspendedPackages));
        release.UnionWith(plan.RunnablePackages);
        release.ExceptWith(plan.SuspendedPackages);
        var toRelease = release.Where(p => IsInstalled(context, p)).ToArray();
        if (toRelease.Length > 0)
        {
            var failed = dpm.SetPackagesSuspended(admin, toRelease, false);
            if (failed is { Length: > 0 })
            {
                HeadLog.Warn(Tag, $"Could not un-suspend: {string.Join(", ", failed)}");
                events.Add(Event(PolicyEventKind.ReleaseFailed, $"Couldn’t un-suspend (kept quarantined): {string.Join(", ", failed)}"));
            }
        }

        // Diagnostic: the allowlisted apps (GitHub / Gemini / Maps / reMarkable) must end up runnable after
        // the release pass. If any is STILL suspended, name it in the log — this pins down why "Gemini
        // blocked by your administrator" persisted (a stuck suspension vs. a managed-account block, which is
        // not suspension at all). Also names the installed id, so a Gemini shipped under a different package
        // than com.google.android.apps.bard shows up as simply not-installed here.
        foreach (var allowlisted in PolicyContext.AllowlistedPackages)
        {
            if (!IsInstalled(context, allowlisted))
            {
                events.Add(Event(PolicyEventKind.Applied, $"Allowlisted app not installed under this id: {allowlisted}"));
                continue;
            }
            try
            {
                if (!plan.SuspendedPackages.Contains(allowlisted) && dpm.IsPackageSuspended(admin, allowlisted))
                {
                    events.Add(Event(PolicyEventKind.ReleaseFailed, $"Allowlisted but still suspended: {allowlisted}"));
                }
            }
            catch (Java.Lang.Exception)
            {
                // IsPackageSuspended throws NameNotFound for an unknown package; already guarded by IsInstalled.
            }
        }

        ApplyLoginBrowserConfig(context, dpm, admin, plan.LoginBrowser, events);
        GrantPermissions(dpm, admin, plan, events);
        GrantSelfBluetoothPermission(dpm, admin, context, events);
        GrantSelfCallAnswering(dpm, admin, context, events);
        GrantSelfLocationForHotspotGate(dpm, admin, context, events);
        ApplyResetProtection(dpm, admin, context, events);
        PinHomeActivity(dpm, admin, context);
        PinRestrictedBrowser(dpm, admin, context);
        BrowserTabsService.Offer(context, plan.OffersCustomTabs);
        HeadLog.Info(Tag, $"Policy applied: {plan.UserRestrictions.Count} restrictions, {installed.Length} packages suspended, {plan.PermissionGrants.Count} permission grants.");

        // A rolling audit line per pass; consecutive-identical lines collapse, so this records once
        // and re-records only when the counts change (a newly suspended app, a resolved failure).
        events.Add(Event(PolicyEventKind.Applied,
            $"{plan.UserRestrictions.Count} restrictions · {installed.Length} suspended · {toRelease.Length} released · {plan.PermissionGrants.Count} grants · admin {(plan.LoginBrowser.BlockNonAllowlisted ? "on" : "off")}"));
        new PolicyAuditStore(context).Append(events);
    }

    private static void ApplyPrivateDns(Context context, PolicyPlan plan, List<PolicyEvent> events)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        var admin = AdminComponent(context);

        // Skipped, not attempted, while there is no active network: the platform throws a bare,
        // uninformative RuntimeException for this call before the DNS-resolver stack is up (early
        // after boot/provisioning, or mid Wi-Fi transition), and ApplyCurrentPolicy is invoked from
        // several places (HomeActivity, UnlockActivity, PackageWatcher) that never wait for
        // connectivity — so this was firing, and failing, on every single pass while offline. It is
        // retried on the very next pass once a network is up, same as the exception-driven retry below.
        if (!HasActiveNetwork(context))
        {
            HeadLog.Info(Tag, $"Skipping private DNS this pass: no active network yet.");
        }
        else
        {
            try
            {
                // Returns a PrivateDnsSet result (it does not throw for a non-serving host): NoError,
                // ErrorFailureSetting, or ErrorHostNotServing. The old code ignored it, so a silent
                // HostNotServing looked like success while the family DNS never applied (adult/SafeSearch
                // went unenforced). Record the specific outcome so a real on-device failure is diagnosable.
                var result = dpm.SetGlobalPrivateDnsModeSpecifiedHost(admin, plan.PrivateDnsHost);
                if (result != PrivateDnsSet.NoError)
                {
                    var reason = result == PrivateDnsSet.ErrorHostNotServing
                        ? "host isn’t serving DNS-over-TLS (unreachable now)"
                        : "the platform rejected the setting";
                    HeadLog.Warn(Tag, $"Private DNS not set to {plan.PrivateDnsHost}: {reason} ({result}).");
                    events.Add(Event(PolicyEventKind.ConfigFailed,
                        $"Private DNS not set to {plan.PrivateDnsHost}: {reason} ({result})."));
                }
            }
            catch (Java.Lang.Exception e)
            {
                // A thrown exception (vs the result code above) is usually an invalid host or a transient
                // state; retried on the next pass. The device logged a bare "RuntimeException" with no
                // message, so surface the full chain — a RuntimeException from DevicePolicyManager typically
                // WRAPS a more specific cause (ServiceSpecificException / SecurityException) whose message
                // names the real reason. Include the cause's type and message so the next log is diagnosable.
                var detail = DescribeThrowable(e);
                HeadLog.Warn(Tag, $"Could not set private DNS to {plan.PrivateDnsHost} yet: {detail}");
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t set private DNS to {plan.PrivateDnsHost} yet: {detail}"));
            }
        }
    }

    private static PolicyEvent Event(PolicyEventKind kind, string summary) =>
        new(DateTimeOffset.UtcNow, kind, summary);

    // A readable one-liner for a thrown Java exception: its Java class (not the .NET wrapper's type), its
    // message, its top frames as class.method, and the same for each cause — because a bare RuntimeException
    // often carries the real reason only on its cause, or only in where it was thrown from.
    private static string DescribeThrowable(Java.Lang.Throwable e)
    {
        var chain = new List<JavaThrowableLink>();
        for (Java.Lang.Throwable? t = e; t is not null && chain.Count <= JavaThrowableText.MaxCauses; t = t.Cause)
        {
            var frames = (t.GetStackTrace() ?? [])
                .Take(JavaThrowableText.FramesPerLink)
                .Select(frame => $"{frame.ClassName}.{frame.MethodName}")
                .ToList();
            chain.Add(new JavaThrowableLink(t.Class.Name, t.Message, frames));
        }
        return JavaThrowableText.Describe(chain, Storyworthtelling.Diagnostics.ExceptionShape.Describe(e));
    }

    /// <summary>
    /// Restarts the device. Only a device owner may reboot without user
    /// interaction, and only when there is no ongoing call (the platform throws
    /// otherwise) — callers surface that as an inline status.
    /// </summary>
    public static void Reboot(Context context)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        dpm.Reboot(AdminComponent(context));
    }

    /// <summary>
    /// Cutover finalization: irreversibly (short of a recovery-mode factory
    /// reset) disables debugging. Callable only from an active admin session.
    /// </summary>
    public static void LockDownDebugging(Context context)
    {
        var store = new BlocklistStore(context);
        store.DebuggingLockedDown = true;
        new PolicyAuditStore(context).Record(PolicyEventKind.CutoverFinalized,
            "Cutover finalized: debugging locked down irreversibly.");
        ApplyCurrentPolicy(context);
    }

    /// <summary>
    /// Force-grants the hard-restricted permissions the Communication app needs
    /// (READ_SMS, READ_CALL_LOG). The APK is whitelisted at install time, which
    /// only un-restricts these; the device-owner grant is what actually turns
    /// them on — with no runtime dialog, across silent reinstalls, and pinned so
    /// Android's unused-app auto-reset can't revoke them.
    /// </summary>
    private static void GrantPermissions(DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan, List<PolicyEvent> events)
    {
        foreach (var grant in plan.PermissionGrants)
        {
            try
            {
                // Returns false (or throws) if the target app isn't installed yet
                // or the permission isn't whitelisted; the next policy pass (e.g.
                // after the update worker installs it) retries, so a single miss
                // must not abort the rest of the lockdown.
                if (!dpm.SetPermissionGrantState(admin, grant.Package, grant.Permission,
                        PermissionGrantState.Granted))
                {
                    HeadLog.Warn(Tag, $"Could not grant {grant.Permission} to {grant.Package} yet; will retry next policy pass.");
                    events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t grant {grant.Permission} to {grant.Package} yet (will retry)."));
                }
            }
            catch (Java.Lang.Exception e)
            {
                HeadLog.Warn(Tag, $"Could not grant {grant.Permission} to {grant.Package} yet: {e.Message}");
                events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t grant {grant.Permission} to {grant.Package} yet: {e.Message}"));
            }
        }
    }

    /// <summary>
    /// Self-grants BLUETOOTH_CONNECT (Android 12+) so the Connectivity panel's Bluetooth
    /// On/Off toggle can call BluetoothAdapter.Enable()/Disable() without crashing. The
    /// manifest's &lt;uses-permission&gt; alone does not grant a dangerous runtime permission,
    /// and there is no way to show the normal runtime-permission dialog on a kiosk with no
    /// chrome around the app; the device owner can grant a permission to any package —
    /// including itself — the same way GrantPermissions grants Communication its SMS/
    /// call-log permissions, with no dialog and surviving a silent reinstall.
    /// </summary>
    private static void GrantSelfBluetoothPermission(DevicePolicyManager dpm, ComponentName admin, Context context, List<PolicyEvent> events)
    {
        try
        {
            if (!dpm.SetPermissionGrantState(admin, context.PackageName!, Manifest.Permission.BluetoothConnect,
                    PermissionGrantState.Granted))
            {
                HeadLog.Warn(Tag, "Could not self-grant BLUETOOTH_CONNECT yet; will retry next policy pass.");
                events.Add(Event(PolicyEventKind.GrantFailed, "Couldn’t self-grant BLUETOOTH_CONNECT yet (will retry)."));
            }
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn(Tag, $"Could not self-grant BLUETOOTH_CONNECT yet: {e.Message}");
            events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t self-grant BLUETOOTH_CONNECT yet: {e.Message}"));
        }
    }

    /// <summary>
    /// Self-grants ANSWER_PHONE_CALLS so Flyleaf's answer screen can answer and decline a ringing call (Phase 2,
    /// release 1). Refused, a ringing call opens the phone app's own screen as before.
    /// </summary>
    private static void GrantSelfCallAnswering(DevicePolicyManager dpm, ComponentName admin, Context context, List<PolicyEvent> events)
    {
        try
        {
            if (!dpm.SetPermissionGrantState(admin, context.PackageName!, Manifest.Permission.AnswerPhoneCalls,
                    PermissionGrantState.Granted))
            {
                HeadLog.Warn(Tag, "Could not self-grant ANSWER_PHONE_CALLS yet; will retry next policy pass.");
                events.Add(Event(PolicyEventKind.GrantFailed, "Couldn’t self-grant ANSWER_PHONE_CALLS yet (will retry)."));
            }
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn(Tag, $"Could not self-grant ANSWER_PHONE_CALLS yet: {e.GetType().Name}");
            events.Add(Event(PolicyEventKind.GrantFailed, "Couldn’t self-grant ANSWER_PHONE_CALLS yet."));
        }
    }

    /// <summary>
    /// The hotspot gate needs to see which saved networks are in range, and a Wi-Fi scan result is empty unless
    /// the app holds location permission (in the background too) and device location is on. The device owner
    /// grants both to itself and keeps location on; a refusal leaves the gate's sight Unknown, which keeps the
    /// hotspot closed. Not verified on a device (Android 12+ limits what a device owner may grant itself).
    /// </summary>
    // After any wipe, including one from recovery mode that no app can stop, the phone asks for the partner's
    // Google account. With none entered the policy is cleared. Needs Android 11 and a device owner.
    private static void ApplyResetProtection(DevicePolicyManager dpm, ComponentName admin, Context context, List<PolicyEvent> events)
    {
        try
        {
            var accounts = FactoryResetGuard.Accounts(new BlocklistStore(context).ResetProtectionAccounts);
            if (!FactoryResetGuard.Enabled(accounts))
            {
                dpm.SetFactoryResetProtectionPolicy(admin, null);
                return;
            }

            var policy = new FactoryResetProtectionPolicy.Builder()
                .SetFactoryResetProtectionAccounts(accounts.ToList())!
                .SetFactoryResetProtectionEnabled(true)!
                .Build();
            dpm.SetFactoryResetProtectionPolicy(admin, policy);
        }
        catch (Exception e)
        {
            HeadLog.Warn(Tag, $"Could not set factory reset protection: {e.GetType().Name}");
            events.Add(Event(PolicyEventKind.ConfigFailed, "Couldn’t set reset protection."));
        }
    }

    private static void GrantSelfLocationForHotspotGate(DevicePolicyManager dpm, ComponentName admin, Context context, List<PolicyEvent> events)
    {
        foreach (var permission in new[] { Manifest.Permission.AccessFineLocation, Manifest.Permission.AccessBackgroundLocation })
        {
            try
            {
                if (!dpm.SetPermissionGrantState(admin, context.PackageName!, permission, PermissionGrantState.Granted))
                {
                    HeadLog.Warn(Tag, $"Could not self-grant {permission} yet; will retry next policy pass.");
                    events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t self-grant {permission} yet (will retry)."));
                }
            }
            catch (Java.Lang.Exception e)
            {
                HeadLog.Warn(Tag, $"Could not self-grant {permission} yet: {e.Message}");
                events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t self-grant {permission} yet: {e.Message}"));
            }
        }

        try
        {
            dpm.SetLocationEnabled(admin, true);
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn(Tag, $"Could not keep device location on: {e.Message}");
        }
    }

    /// <summary>
    /// Locks the login browser (Chrome) to the identity-provider hosts via its
    /// enterprise managed configuration: block every URL, allow only the auth
    /// domains, and disable incognito. This is what makes "very limited use for
    /// login" real — without it, the un-suspended browser is an open door (the
    /// Custom Tab's "Open in Chrome" overflow and on-page links both reach the
    /// open internet). Applied through the app-restrictions channel the device
    /// owner already controls; a no-op until Chrome is installed.
    /// </summary>
    private static void ApplyLoginBrowserConfig(
        Context context, DevicePolicyManager dpm, ComponentName admin, LoginBrowserPolicy login, List<PolicyEvent> events)
    {
        if (!IsInstalled(context, login.Package))
        {
            return;
        }

        var restrictions = new Bundle();
        // Incognito is always disabled (1) so nothing sidesteps the managed config.
        restrictions.PutInt("IncognitoModeAvailability", 1);
        if (login.BlockNonAllowlisted)
        {
            // The old lock-to-identity-hosts behavior: "*" blocks everything, the allowlist
            // carves the exceptions back out (Chrome gives the allowlist precedence).
            restrictions.PutStringArray("URLBlocklist", ["*"]);
            restrictions.PutStringArray("URLAllowlist", login.AllowedUrlPatterns.ToArray());
        }
        // Otherwise (the default now): no URL filter, so an app's OAuth Custom Tab can complete its
        // cross-domain login. Chrome is still hidden + non-default, our RestrictedBrowser contains
        // ordinary links, and the filtering DNS blocks adult/social — so this is not a browsing door.

        try
        {
            dpm.SetApplicationRestrictions(admin, login.Package, restrictions);
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn(Tag, $"Could not lock down the login browser {login.Package}: {e.Message}");
            events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t lock down the login browser {login.Package}: {e.Message}"));
        }
    }

    private static void PinHomeActivity(DevicePolicyManager dpm, ComponentName admin, Context context)
    {
        var filter = new IntentFilter(Intent.ActionMain);
        filter.AddCategory(Intent.CategoryHome);
        filter.AddCategory(Intent.CategoryDefault);
        dpm.AddPersistentPreferredActivity(admin, filter,
            new ComponentName(context, Java.Lang.Class.FromType(typeof(HomeActivity))));
    }

    private static void PinRestrictedBrowser(DevicePolicyManager dpm, ComponentName admin, Context context)
    {
        var browser = new ComponentName(context, Java.Lang.Class.FromType(typeof(RestrictedBrowserActivity)));
        // market:// is pinned here too, so the Play Store is never the handler for a Play link: the
        // restricted browser refuses it and shows its Blocked notice instead.
        foreach (var scheme in new[] { "http", "https", "market" })
        {
            var filter = new IntentFilter(Intent.ActionView);
            filter.AddCategory(Intent.CategoryDefault);
            filter.AddCategory(Intent.CategoryBrowsable);
            filter.AddDataScheme(scheme);
            dpm.AddPersistentPreferredActivity(admin, filter, browser);
        }
    }

    private static IReadOnlySet<string> QueryBrowserPackages(Context context)
    {
        var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse("https://example.com"));
        intent.AddCategory(Intent.CategoryBrowsable);
        return QueryPackages(context, intent);
    }

    // The never-visible categories (games / social / dating / gambling / short-form, and anything rated M
    // or above on Play): every launchable app whose declared category, curated id or stored Play rating
    // falls in one, hard-suspended by the plan. The pure HardBlock rule is unit-tested; this only supplies
    // the installed (package, category) facts and the ratings PlayRatings last read (no network here).
    private static IReadOnlySet<string> QueryNeverVisiblePackages(Context context)
    {
        var launcher = new Intent(Intent.ActionMain);
        launcher.AddCategory(Intent.CategoryLauncher);
        var installed = context.PackageManager!
            .QueryIntentActivities(launcher, PackageInfoFlags.MatchAll)
            .Select(r => (r.ActivityInfo!.PackageName!,
                (int)(r.ActivityInfo.ApplicationInfo?.Category ?? ApplicationCategories.Undefined)))
            .ToList();
        return HardBlock.Detect(installed, PlayRatings.Load(context));
    }

    // Every package with a launcher entry — the apps the owner can see. Everything here that the plan
    // does not suspend is actively released (visibility IS runnability).
    internal static IReadOnlyList<string> QueryLaunchablePackages(Context context)
    {
        var launcher = new Intent(Intent.ActionMain);
        launcher.AddCategory(Intent.CategoryLauncher);
        return context.PackageManager!
            .QueryIntentActivities(launcher, PackageInfoFlags.MatchAll)
            .Select(r => r.ActivityInfo!.PackageName!)
            .Distinct()
            .ToList();
    }

    private static IReadOnlySet<string> QueryOtherHomePackages(Context context)
    {
        var intent = new Intent(Intent.ActionMain);
        intent.AddCategory(Intent.CategoryHome);
        var homes = QueryPackages(context, intent);
        homes.Remove(context.PackageName!);
        return homes;
    }

    // The platform's recents component (config_recentsComponentName, e.g. Pixel Launcher's Quickstep),
    // which runs the swipe-up gesture. An internal resource, so it is looked up by name; a build that
    // does not have it names no package and the plan suspends every other home as before.
    internal static string? QuerySystemRecentsPackage(Context context)
    {
        try
        {
            var system = Android.Content.Res.Resources.System!;
            var id = system.GetIdentifier("config_recentsComponentName", "string", "android");
            var package = id == 0 ? null : SystemRecents.PackageFrom(system.GetString(id));
            return package is not null && IsInstalled(context, package) ? package : null;
        }
        catch (Android.Content.Res.Resources.NotFoundException e)
        {
            HeadLog.Warn(Tag, $"Could not read the recents component: {e.Message}");
            return null;
        }
    }

    private static HashSet<string> QueryPackages(Context context, Intent intent)
    {
        return context.PackageManager!
            .QueryIntentActivities(intent, PackageInfoFlags.MatchAll)
            .Select(resolveInfo => resolveInfo.ActivityInfo!.PackageName!)
            .ToHashSet();
    }

    private static bool IsInstalled(Context context, string packageName)
    {
        try
        {
            context.PackageManager!.GetPackageInfo(packageName, (PackageInfoFlags)0);
            return true;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return false;
        }
    }

    private static bool HasActiveNetwork(Context context)
    {
        var connectivity = (ConnectivityManager?)context.GetSystemService(Context.ConnectivityService);
        var network = connectivity?.ActiveNetwork;
        if (network is null)
        {
            return false;
        }

        var capabilities = connectivity!.GetNetworkCapabilities(network);
        return capabilities is not null && capabilities.HasCapability(NetCapability.Internet);
    }
}
