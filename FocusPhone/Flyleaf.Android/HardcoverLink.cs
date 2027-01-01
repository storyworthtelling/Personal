using Android.App;
using Android.App.Admin;
using Android.Content;
using Android.Database;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Flyleaf;

/// <summary>What Hardcover's state provider answered (plan §3), or nothing when Hardcover is absent or unreadable.</summary>
public sealed record HardcoverView(
    bool IsOwner,
    bool AdminActive,
    bool VaultKept,
    bool FileRead,
    string HotspotReason,
    int PolicyRefusals,
    int? Release);

/// <summary>
/// Everything Flyleaf says to Hardcover and reads from it once the lockdown moves (release 3): its state, the news
/// only Flyleaf hears (installs, Wi-Fi, the shelf's hidden-for-now list, Home, media readings), Suspend too and the
/// ring relay. Each is an explicit broadcast under its signature permission; logs name the contract and the outcome
/// only, never a package or a caller.
/// </summary>
public static class HardcoverLink
{
    private const string Tag = "FlyleafHardcover";

    /// <summary>Hardcover's state, or null with no Hardcover, one that refuses the read, or no row.</summary>
    public static HardcoverView? Read(Context context)
    {
        try
        {
            var uri = Android.Net.Uri.Parse("content://" + HardcoverContract.StateAuthority)!;
            using ICursor? cursor = context.ContentResolver!.Query(uri, null, null, null, null);
            if (cursor is null || !cursor.MoveToFirst())
            {
                return null;
            }
            int Int(string column) => cursor.GetColumnIndex(column) is >= 0 and var i ? cursor.GetInt(i) : 0;
            var releaseAt = cursor.GetColumnIndex("release");
            var hotspotAt = cursor.GetColumnIndex("hotspot_reason");
            return new HardcoverView(
                IsOwner: Int("is_owner") == 1,
                AdminActive: Int("admin_active") == 1,
                VaultKept: Int("vault_kept") == 1,
                FileRead: Int("file_read") == 1,
                HotspotReason: hotspotAt >= 0 ? cursor.GetString(hotspotAt) ?? string.Empty : string.Empty,
                PolicyRefusals: Int("policy_refusals"),
                // Release 2 has no such column: it answers no release, so the transfer waits for the next Hardcover.
                Release: releaseAt >= 0 ? cursor.GetInt(releaseAt) : null);
        }
        catch (Exception e) when (e is Java.Lang.SecurityException or Java.Lang.IllegalArgumentException or Java.Lang.IllegalStateException)
        {
            return null;
        }
    }

    /// <summary>Flyleaf's part in the lockdown (plan §6.3–§6.6), from the platform's answer.</summary>
    public static Codex.Domain.Policy.LockdownRole Role(Context context) =>
        Codex.Domain.Policy.LockdownRole.For(PolicyManager.IsDeviceOwner(context), HoldsTheLockdown(context));

    /// <summary>Whether Hardcover holds the lockdown: asked of the platform, which knows without Hardcover's help.</summary>
    public static bool HoldsTheLockdown(Context context)
    {
        try
        {
            var dpm = (DevicePolicyManager)context.GetSystemService(Context.DevicePolicyService)!;
            return dpm.IsDeviceOwnerApp(HardcoverContract.Package);
        }
        catch (Java.Lang.SecurityException)
        {
            return false;
        }
    }

    /// <summary>Something the policy reads changed: Hardcover applies it again.</summary>
    public static void Nudge(Context context) => SendNews(context, HardcoverContract.PolicyNudgeAction, "nudge", null);

    /// <summary>The shelf's whole hidden-for-now list, with when each ends.</summary>
    public static void HiddenForNow(Context context, IReadOnlyDictionary<string, DateTimeOffset> hidden) =>
        SendNews(context, HardcoverContract.HiddenForNowAction, "hidden-for-now", intent =>
        {
            var packages = hidden.Keys.Order(StringComparer.Ordinal).ToArray();
            intent.PutExtra(HardcoverContract.PackagesExtra, packages);
            intent.PutExtra(HardcoverContract.UntilExtra, packages.Select(p => hidden[p].ToUnixTimeMilliseconds()).ToArray());
        });

    /// <summary>The home came to the front: Home pressed, which ends a locked session.</summary>
    public static void Home(Context context) => SendNews(context, HardcoverContract.HomeAction, "home", null);

    /// <summary>A watched app's media reading (Pulp's codec text), for a locked session.</summary>
    public static void Reading(Context context, string encoded) =>
        SendNews(context, HardcoverContract.ReadingAction, null, intent => intent.PutExtra(HardcoverContract.ReadingExtra, encoded));

    /// <summary>
    /// Suspend too (H12), or its undo inside the window (H13). The answer comes back on the main thread: kept,
    /// refused or not owner, as the result code says; silence reads as refused.
    /// </summary>
    public static void Suspend(Context context, string package, bool undo, Action<bool>? answered = null)
    {
        var app = context.ApplicationContext ?? context;
        var contract = "suspend";
        var before = ContractCourier.Before(app, HardcoverContract.Package, HardcoverContract.RequestSuspendPermission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, before));
            answered?.Invoke(false);
            return;
        }
        var intent = new Intent(HardcoverContract.SuspendAction);
        intent.SetComponent(new ComponentName(HardcoverContract.Package, HardcoverContract.SuspendReceiver));
        intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
        intent.PutExtra(HardcoverContract.PackageExtra, package);
        intent.PutExtra(HardcoverContract.UndoExtra, undo);
        app.SendOrderedBroadcast(intent, HardcoverContract.RequestSuspendPermission,
            new Answered(code =>
            {
                var kept = code == HardcoverContract.SuspendKept;
                HeadLog.Info(LogSources.Contract(contract), $"SUSPEND {(undo ? "undo" : "ask")}: {(kept ? "kept" : code == HardcoverContract.SuspendNotOwner ? "not owner" : "refused")}");
                answered?.Invoke(kept);
            }),
            null, (Result)HardcoverContract.SuspendRefused, null, null);
    }

    /// <summary>
    /// The ring relay (H16, owner's ruling: relay first): Hardcover starts Flyleaf's answer screen with the device
    /// owner's exemption. <paramref name="answered"/> hears whether it was sent, on the main thread, so the caller
    /// can fall back to the full-screen notification.
    /// </summary>
    public static bool RelayRing(Context context, PendingIntent answerScreen, Action<bool> answered)
    {
        var app = context.ApplicationContext ?? context;
        var contract = "ring";
        var before = ContractCourier.Before(app, HardcoverContract.Package, HardcoverContract.RelayRingPermission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, before));
            return false;
        }
        var intent = new Intent(HardcoverContract.RingAction);
        intent.SetComponent(new ComponentName(HardcoverContract.Package, HardcoverContract.RingReceiver));
        intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
        intent.PutExtra(HardcoverContract.RingExtra, answerScreen);
        app.SendOrderedBroadcast(intent, HardcoverContract.RelayRingPermission,
            new Answered(code => answered(code == (int)Result.Ok)), null, Result.Canceled, null, null);
        return true;
    }

    private static void SendNews(Context context, string action, string? said, Action<Intent>? fill)
    {
        var app = context.ApplicationContext ?? context;
        var contract = "shelf-news";
        var before = ContractCourier.Before(app, HardcoverContract.Package, HardcoverContract.ShelfNewsPermission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, before));
            return;
        }
        try
        {
            var intent = new Intent(action);
            intent.SetComponent(new ComponentName(HardcoverContract.Package, HardcoverContract.ShelfNewsReceiver));
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            fill?.Invoke(intent);
            app.SendBroadcast(intent, HardcoverContract.ShelfNewsPermission);
            if (said is not null)
            {
                Android.Util.Log.Info(Tag, $"SHELF NEWS {said} sent");
            }
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(contract), ContractBroadcast.SendLine(contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }

    private sealed class Answered(Action<int> heard) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent) => heard((int)ResultCode);
    }
}
