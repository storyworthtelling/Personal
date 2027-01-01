using Android.App.Admin;
using Android.Content;
using Android.Content.PM;
using Android.Net;
using Android.OS;
using Codex.Domain.Diagnostics;
using Codex.Ui;
using Hardcover.Domain.Apps;
using Hardcover.Domain.Policy;
using Hardcover.Infrastructure.Apps;
using Storyworthtelling.Lockdown;

namespace Hardcover;

/// <summary>
/// The single choke point that applies device-owner policy, moved from Flyleaf (plan §5.2). Every decision is
/// <see cref="PolicyPlanBuilder"/>'s; this gathers the device facts and applies the plan verbatim. Its inputs are the
/// lockdown Hardcover chose (<c>LockdownChoice</c>): the copy it read from Drive, or with none the strictest (H23).
/// <para>
/// <b>Passive until it is the device owner.</b> Every entry returns at once, logging <c>POLICY skipped: not owner</c>
/// once a process, unless <see cref="IsDeviceOwner"/>; <c>PassiveGuardTests</c> holds every DevicePolicyManager
/// call in this head behind that check. In release 2 Hardcover never is the owner, so nothing here runs on a phone.
/// </para>
/// <para>
/// Release 2 enforces what the file says with Admin mode closed, the hotspot closed and no timed release: the
/// Admin session, the hotspot gate and the locked and timed hand-offs move in with the transfer (release 3).
/// </para>
/// </summary>
public static class PolicyManager
{
    private const string Tag = "HardcoverPolicy";
    private static int saidPassive;

    public static ComponentName AdminComponent(Context context) =>
        new(context, Java.Lang.Class.FromType(typeof(HardcoverAdminReceiver)));

    public static bool IsDeviceOwner(Context context)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        return dpm.IsDeviceOwnerApp(context.PackageName);
    }

    public static void ApplyCurrentPolicy(Context context)
    {
        if (!IsDeviceOwner(context))
        {
            if (Interlocked.Exchange(ref saidPassive, 1) == 0)
            {
                HeadLog.Info(Tag, "POLICY skipped: not owner");
            }
            return;
        }

        var snapshot = LockdownKeeper.Current(context);
        Apply(context, PolicyPlanBuilder.Build(BuildPolicyContext(context, snapshot)), snapshot);
        // Once Hardcover is the owner it is the only writer of the sealed file (plan §6.3).
        LockdownKeeper.WriteInBackground(context);
    }

    /// <summary>What the plan would suspend right now, for the locked and timed hand-offs.</summary>
    internal static IReadOnlySet<string> PlannedSuspendedPackages(Context context)
    {
        var snapshot = LockdownKeeper.Current(context);
        return PolicyPlanBuilder.Build(BuildPolicyContext(context, snapshot)).SuspendedPackages;
    }

    /// <summary>Whether the owner's Admin session is open now, read live from the persisted machine.</summary>
    internal static bool AdminModeActive(Context context) =>
        new UnlockStore(context).LoadMachine(new SystemClockAdapter(), LockdownKeeper.Current(context).UnlockDelay).CurrentState
            == Hardcover.Domain.Unlock.UnlockState.AdminActive;

    private static PolicyContext BuildPolicyContext(Context context, LockdownSnapshot snapshot)
    {
        var ratings = Ratings(snapshot);
        var neverVisible = QueryNeverVisiblePackages(context, ratings);
        var now = DateTimeOffset.UtcNow;
        return new PolicyContext(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: QueryBrowserPackages(context),
            OtherHomePackages: QueryOtherHomePackages(context),
            // Locked down always (H45): nothing Hardcover runs ever opens debugging again.
            DebuggingLockedDown: true,
            NeverVisiblePackages: neverVisible,
            AdminModeActive: AdminModeActive(context),
            SystemRecentsPackage: QuerySystemRecentsPackage(context),
            TimedReleasedPackages: TimedReleases.Active(new TimedReleaseStore(context).Load(), now),
            BlockedPackages: snapshot.SuspendedApps.ToHashSet(StringComparer.Ordinal),
            // Every pass is a look at the hotspot gate (HotspotWatch keeps its memory between looks).
            HotspotOpen: HotspotWatch.Observe(context).Open,
            UnapprovedPackages: QueryUnapprovedPackages(context, snapshot),
            SignInSites: snapshot.SignInSites,
            // What Flyleaf's shelf hid for now; the suspend that goes with it is the lockdown's.
            HiddenForNowPackages: new HardcoverState(context).HiddenForNow.ActiveAt(now).ToHashSet(StringComparer.Ordinal));
    }

    internal static RatingBook Ratings(LockdownSnapshot snapshot) =>
        snapshot.PlayRatings is { } json ? RatingBookCodec.Decode(json.GetRawText()) : RatingBook.Empty;

    /// <summary>Apps from Play waiting for the owner's approval, for Admin mode's card.</summary>
    internal static IReadOnlyList<string> WaitingForApproval(Context context)
    {
        var pm = context.PackageManager!;
        return QueryUnapprovedPackages(context, LockdownKeeper.Current(context))
            .Where(package => SourceOf(pm, package) == InstallSource.Play)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Never seeded here: a list the file did not mark seeded is taken as it is, so nothing is approved just for being
    // installed when Hardcover takes over (fail closed, H23).
    private static IReadOnlySet<string> QueryUnapprovedPackages(Context context, LockdownSnapshot snapshot)
    {
        var pm = context.PackageManager!;
        var installed = QueryLaunchablePackages(context)
            .Select(package => new InstalledApp(package, SourceOf(pm, package)))
            .ToList();
        var exempt = installed.Select(a => a.Package).Where(PlayRating.IsExempt).ToHashSet(StringComparer.Ordinal);
        return AppAllowlist.Unapproved(installed, snapshot.ApprovedApps.ToHashSet(StringComparer.Ordinal), exempt);
    }

    private static InstallSource SourceOf(PackageManager pm, string package)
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
            // Not readable: not from Play, which holds it until the owner looks. Failing open would let an app through
            // exactly when the check cannot see it.
            return InstallSource.Other;
        }
    }

    private static void Apply(Context context, PolicyPlan plan, LockdownSnapshot snapshot)
    {
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        var admin = AdminComponent(context);
        var events = new List<PolicyEvent>();

        foreach (var restriction in plan.UserRestrictions)
        {
            dpm.AddUserRestriction(admin, restriction);
        }
        foreach (var restriction in AndroidUserRestrictions.ToClear(plan.UserRestrictions))
        {
            dpm.ClearUserRestriction(admin, restriction);
        }

        // Every account type the device knows is unlocked one by one: the plan locks none (no Cigna exception), and a
        // type Flyleaf's exception locked is released here, with the device-wide restriction above now in force.
        ReleaseAccountLocks(context, dpm, admin, plan, events);

        if (plan.EnforceAutoTime)
        {
            dpm.SetAutoTimeEnabled(admin, true);
            dpm.SetAutoTimeZoneEnabled(admin, true);
        }

        if (!dpm.SetStatusBarDisabled(admin, plan.DisableStatusBar))
        {
            HeadLog.Warn(Tag, "Could not disable the status bar; not permitted in the current state.");
            events.Add(Event(PolicyEventKind.ConfigFailed, "Couldn’t disable the status bar (not permitted in the current state)."));
        }

        // The DNS call resolves the host, which the platform refuses on the main thread, so it runs on its own.
        var app = context.ApplicationContext ?? context;
        Task.Run(() =>
        {
            try
            {
                var dnsEvents = new List<PolicyEvent>();
                ApplyPrivateDns(app, plan, dnsEvents);
                if (dnsEvents.Count > 0)
                {
                    new PolicyAuditStore(app).Append(dnsEvents);
                }
            }
            catch (Exception e)
            {
                HeadLog.Warn(Tag, $"Private DNS pass failed: {Storyworthtelling.Diagnostics.ExceptionShape.Describe(e)}");
            }
        });

        foreach (var package in plan.UnhiddenPackages)
        {
            try
            {
                dpm.SetApplicationHidden(admin, package, false);
            }
            catch (Java.Lang.Exception e)
            {
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t un-hide {package}: {DescribeThrowable(e)}"));
            }
        }

        var installed = plan.SuspendedPackages.Where(p => IsInstalled(context, p)).ToArray();
        if (installed.Length > 0)
        {
            var failed = dpm.SetPackagesSuspended(admin, installed, true);
            if (failed is { Length: > 0 })
            {
                events.Add(Event(PolicyEventKind.SuspendFailed, $"Couldn’t suspend: {string.Join(", ", failed)}"));
            }
        }

        // Visibility is runnability: every launchable app the plan does not suspend is actively released.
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
                events.Add(Event(PolicyEventKind.ReleaseFailed, $"Couldn’t un-suspend (kept quarantined): {string.Join(", ", failed)}"));
            }
        }

        // H20: Hardcover and Flyleaf cannot be uninstalled.
        foreach (var package in plan.UninstallBlocked.Where(p => IsInstalled(context, p)))
        {
            try
            {
                dpm.SetUninstallBlocked(admin, package, true);
            }
            catch (Java.Lang.Exception e)
            {
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t block uninstalling {package}: {DescribeThrowable(e)}"));
            }
        }

        ApplyLoginBrowserConfig(context, dpm, admin, plan.LoginBrowser, events);
        GrantPermissions(dpm, admin, plan, events);
        KeepLocationOn(dpm, admin);
        ApplyResetProtection(dpm, admin, snapshot, events);
        PinHome(context, dpm, admin, plan, events);
        PinBrowser(dpm, admin, plan);
        BrowserTabsService.Offer(context, plan.OffersCustomTabs);

        new HardcoverState(context).CountRefusals(events.Count(e => PolicyLogLines.IsProblem(e.Kind)));
        events.Add(Event(PolicyEventKind.Applied,
            $"{plan.UserRestrictions.Count} restrictions · {installed.Length} suspended · {toRelease.Length} released · {plan.PermissionGrants.Count} grants"));
        new PolicyAuditStore(context).Append(events);
    }

    private static void ReleaseAccountLocks(Context context, DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan, List<PolicyEvent> events)
    {
        var types = (Android.Accounts.AccountManager.Get(context)!.GetAuthenticatorTypes() ?? [])
            .Select(d => d.Type)
            .Where(t => !string.IsNullOrEmpty(t))
            .Distinct();
        foreach (var type in types)
        {
            try
            {
                dpm.SetAccountManagementDisabled(admin, type!, plan.LockedAccountTypes.Contains(type!));
            }
            catch (Java.Lang.Exception e)
            {
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t set the account lock on {type}: {DescribeThrowable(e)}"));
            }
        }
    }

    private static void ApplyPrivateDns(Context context, PolicyPlan plan, List<PolicyEvent> events)
    {
        if (!HasActiveNetwork(context))
        {
            return; // retried on the next pass once a network is up
        }
        var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
        try
        {
            var result = dpm.SetGlobalPrivateDnsModeSpecifiedHost(AdminComponent(context), plan.PrivateDnsHost);
            if (result != PrivateDnsSet.NoError)
            {
                events.Add(Event(PolicyEventKind.ConfigFailed, $"Private DNS not set to {plan.PrivateDnsHost} ({result})."));
            }
        }
        catch (Java.Lang.Exception e)
        {
            events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t set private DNS to {plan.PrivateDnsHost} yet: {DescribeThrowable(e)}"));
        }
    }

    private static void GrantPermissions(DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan, List<PolicyEvent> events)
    {
        foreach (var grant in plan.PermissionGrants)
        {
            try
            {
                if (!dpm.SetPermissionGrantState(admin, grant.Package, grant.Permission, PermissionGrantState.Granted))
                {
                    events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t grant {grant.Permission} to {grant.Package} yet (will retry)."));
                }
            }
            catch (Java.Lang.Exception e)
            {
                events.Add(Event(PolicyEventKind.GrantFailed, $"Couldn’t grant {grant.Permission} to {grant.Package} yet: {e.GetType().Name}"));
            }
        }
    }

    // A Wi-Fi scan is empty with device location off, and the hotspot gate reads scans (H15).
    private static void KeepLocationOn(DevicePolicyManager dpm, ComponentName admin)
    {
        try
        {
            dpm.SetLocationEnabled(admin, true);
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn(Tag, $"Could not keep device location on: {e.GetType().Name}");
        }
    }

    private static void ApplyResetProtection(DevicePolicyManager dpm, ComponentName admin, LockdownSnapshot snapshot, List<PolicyEvent> events)
    {
        try
        {
            var accounts = FactoryResetGuard.Accounts(snapshot.ResetProtectionAccounts);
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

    private static void ApplyLoginBrowserConfig(
        Context context, DevicePolicyManager dpm, ComponentName admin, LoginBrowserPolicy login, List<PolicyEvent> events)
    {
        if (!IsInstalled(context, login.Package))
        {
            return;
        }
        var restrictions = new Bundle();
        restrictions.PutInt("IncognitoModeAvailability", 1);
        if (login.BlockNonAllowlisted)
        {
            restrictions.PutStringArray("URLBlocklist", ["*"]);
            restrictions.PutStringArray("URLAllowlist", login.AllowedUrlPatterns.ToArray());
        }
        try
        {
            dpm.SetApplicationRestrictions(admin, login.Package, restrictions);
        }
        catch (Java.Lang.Exception e)
        {
            events.Add(Event(PolicyEventKind.ConfigFailed, $"Couldn’t lock down the login browser {login.Package}: {e.GetType().Name}"));
        }
    }

    // H17: Flyleaf's home activity, found by asking Flyleaf's package for its HOME entry, since Flyleaf registers it
    // under a generated name. With Flyleaf missing there is no home to pin, which is said once a pass.
    private static void PinHome(Context context, DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan, List<PolicyEvent> events)
    {
        var intent = new Intent(Intent.ActionMain);
        intent.AddCategory(Intent.CategoryHome);
        intent.SetPackage(plan.PinnedHomePackage);
        var home = context.PackageManager!.QueryIntentActivities(intent, PackageInfoFlags.MatchAll).FirstOrDefault()?.ActivityInfo;
        if (home?.Name is not { } name)
        {
            events.Add(Event(PolicyEventKind.ConfigFailed, $"No home activity in {plan.PinnedHomePackage} to pin."));
            return;
        }
        var filter = new IntentFilter(Intent.ActionMain);
        filter.AddCategory(Intent.CategoryHome);
        filter.AddCategory(Intent.CategoryDefault);
        dpm.AddPersistentPreferredActivity(admin, filter, new ComponentName(plan.PinnedHomePackage, name));
    }

    private static void PinBrowser(DevicePolicyManager dpm, ComponentName admin, PolicyPlan plan)
    {
        var browser = new ComponentName(RestrictedBrowserHandoff.Package, plan.PinnedWebHandler);
        // market:// too, so a Play link lands on the browser's Blocked page, never the Play Store.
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
        var browsers = QueryPackages(context, intent);
        browsers.Remove(context.PackageName!); // its own browser is the pinned one, never suspended
        return browsers;
    }

    private static IReadOnlySet<string> QueryNeverVisiblePackages(Context context, RatingBook ratings)
    {
        var launcher = new Intent(Intent.ActionMain);
        launcher.AddCategory(Intent.CategoryLauncher);
        var installed = context.PackageManager!
            .QueryIntentActivities(launcher, PackageInfoFlags.MatchAll)
            .Select(r => (r.ActivityInfo!.PackageName!,
                (int)(r.ActivityInfo.ApplicationInfo?.Category ?? ApplicationCategories.Undefined)))
            .ToList();
        return HardBlock.Detect(installed, ratings);
    }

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
        homes.Remove(PolicyContext.LauncherPackage);
        return homes;
    }

    private static string? QuerySystemRecentsPackage(Context context)
    {
        try
        {
            var system = Android.Content.Res.Resources.System!;
            var id = system.GetIdentifier("config_recentsComponentName", "string", "android");
            var package = id == 0 ? null : SystemRecents.PackageFrom(system.GetString(id));
            return package is not null && IsInstalled(context, package) ? package : null;
        }
        catch (Android.Content.Res.Resources.NotFoundException)
        {
            return null;
        }
    }

    private static HashSet<string> QueryPackages(Context context, Intent intent) =>
        context.PackageManager!
            .QueryIntentActivities(intent, PackageInfoFlags.MatchAll)
            .Select(r => r.ActivityInfo!.PackageName!)
            .ToHashSet();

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
        var capabilities = network is null ? null : connectivity!.GetNetworkCapabilities(network);
        return capabilities is not null && capabilities.HasCapability(NetCapability.Internet);
    }

    private static PolicyEvent Event(PolicyEventKind kind, string summary) => new(DateTimeOffset.UtcNow, kind, summary);

    private static string DescribeThrowable(Java.Lang.Throwable e)
    {
        var chain = new List<JavaThrowableLink>();
        for (Java.Lang.Throwable? t = e; t is not null && chain.Count <= JavaThrowableText.MaxCauses; t = t.Cause)
        {
            var frames = (t.GetStackTrace() ?? [])
                .Take(JavaThrowableText.FramesPerLink)
                .Select(frame => $"{frame.ClassName}.{frame.MethodName}")
                .ToList();
            chain.Add(new JavaThrowableLink(t.Class?.Name ?? "java.lang.Throwable", t.Message, frames));
        }
        return JavaThrowableText.Describe(chain, Storyworthtelling.Diagnostics.ExceptionShape.Describe(e));
    }
}
