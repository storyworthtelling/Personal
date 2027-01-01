using Android.App;
using Android.Content;
using Android.Net;
using Android.Locations;
using Android.Net.Wifi;
using Android.OS;
using Hardcover.Domain.Policy;
using Codex.Ui;

namespace Hardcover;

/// <summary>
/// Carries the hotspot gate (<see cref="HotspotGate"/>) out on the device: reads what the phone can see of
/// Wi-Fi and its own hotspot, keeps the gate's memory between looks, and applies the policy again whenever
/// the verdict changes. The decisions are Domain's and unit-tested; this class gathers facts and persists state.
///
/// Every policy pass looks once (<see cref="Observe"/>, called by PolicyManager), and a running Flyleaf also
/// hears each change as it happens (<see cref="Start"/>) and wakes itself when time alone will change the
/// answer. Not verified on a device.
/// </summary>
public static class HotspotWatch
{
    private const string Tag = "FlyleafHotspot";

    // not copy: the preference file and its keys are wire names, stored on the phone.
    private const string PrefsName = "hotspot-gate";
    private const string OpenKey = "open";
    private const string UnconnectedKey = "unconnected-ticks";
    private const string ClosingKey = "closing-ticks";
    private const string ApRunningKey = "ap-running";
    private const string BootCountKey = "ap-boot-count";

    // not copy: the platform's own broadcast for the hotspot's state. It is hidden from the SDK's constants but
    // is delivered to any registered receiver; its state extra is 10 disabling, 11 disabled, 12 enabling,
    // 13 enabled, 14 failed.
    private const string ApStateAction = "android.net.wifi.WIFI_AP_STATE_CHANGED";
    private const string ApStateExtra = "wifi_state";
    private const int ApEnabling = 12;
    private const int ApEnabled = 13;

    private static readonly object sync = new();
    private static readonly Handler MainHandler = new(Looper.MainLooper!);
    private static Java.Lang.IRunnable? pendingCheck;
    private static bool started;

    /// <summary>Registers for the changes that can move the gate. Called once, from the application's start.</summary>
    public static void Start(Context context)
    {
        var app = context.ApplicationContext ?? context;
        lock (sync)
        {
            if (started)
            {
                return;
            }
            started = true;
        }

        var filter = new IntentFilter();
        filter.AddAction(WifiManager.WifiStateChangedAction!);
        filter.AddAction(WifiManager.ScanResultsAvailableAction!);
        filter.AddAction(ApStateAction);
        app.RegisterReceiver(new ChangeReceiver(), filter, ReceiverFlags.NotExported);

        var connectivity = (ConnectivityManager)app.GetSystemService(Context.ConnectivityService)!;
        var request = new NetworkRequest.Builder().AddTransportType(TransportType.Wifi)!.Build()!;
        connectivity.RegisterNetworkCallback(request, new WifiCallback(app));

        Changed(app);
    }

    /// <summary>One look: reads the facts, steps the gate, keeps its memory and returns the verdict.</summary>
    public static HotspotState Observe(Context context)
    {
        var app = context.ApplicationContext ?? context;
        HotspotState next;
        lock (sync)
        {
            var prefs = app.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
            next = HotspotGate.Observe(Load(prefs), ReadFacts(app, prefs), DateTimeOffset.UtcNow);
            Save(prefs, next);
        }
        ScheduleRecheck(app, next);
        return next;
    }

    /// <summary>The line the hotspot row in Settings shows, or null while the hotspot is available.</summary>
    public static string? Words(Context context)
    {
        var app = context.ApplicationContext ?? context;
        var state = Observe(app);
        var prefs = app.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        return HotspotGate.Words(state, ReadFacts(app, prefs));
    }

    // A change was heard (or time passed): look again, and if the verdict moved, apply the policy so the
    // restriction follows it.
    private static void Changed(Context app)
    {
        bool before;
        lock (sync)
        {
            before = Load(app.GetSharedPreferences(PrefsName, FileCreationMode.Private)!).Open;
        }
        var after = Observe(app).Open;
        if (before == after)
        {
            return;
        }

        HeadLog.Info(Tag, after ? "The hotspot is available." : "The hotspot is off again.");
        PolicyManager.ApplyCurrentPolicy(app);
    }

    private static HotspotFacts ReadFacts(Context app, ISharedPreferences prefs)
    {
        // A hotspot recorded before the last reboot is not running now.
        var running = prefs.GetBoolean(ApRunningKey, false) && prefs.GetInt(BootCountKey, -1) == BootCount(app);
        try
        {
            var wifi = (WifiManager)app.GetSystemService(Context.WifiService)!;
            return new HotspotFacts(wifi.IsWifiEnabled, WifiConnected(app), running, SavedSight(app, wifi));
        }
        catch (Exception e)
        {
            // Facts that cannot be read must not free the hotspot: the gate sees Wi-Fi off, and the policy
            // pass that called it carries on rather than failing with it.
            HeadLog.Warn(Tag, "Couldn’t read the Wi-Fi state, so the hotspot stays off.", e);
            return new HotspotFacts(false, false, running, SavedNetworkSight.Unknown);
        }
    }

    // Connected to any Wi-Fi network. Only networks the owner saved are ever joined on this phone, so a
    // connection stands for a safe network; reading it needs no location permission, unlike a scan.
    private static bool WifiConnected(Context app)
    {
        var connectivity = (ConnectivityManager)app.GetSystemService(Context.ConnectivityService)!;
#pragma warning disable CA1422, CS0618
        var networks = connectivity.GetAllNetworks();
#pragma warning restore CA1422, CS0618
        foreach (var network in networks)
        {
            if (connectivity.GetNetworkCapabilities(network)?.HasTransport(TransportType.Wifi) == true)
            {
                return true;
            }
        }
        return false;
    }

    // Which of the owner's saved networks the latest scan sees. Anything that could make a scan unreliable (no
    // location permission, location off, a failure) is Unknown, which keeps the hotspot closed; an empty scan is
    // Unknown too (SavedNetworks.Sight). The platform scans on its own while Wi-Fi is on, throttled; the latest
    // results are read, never a fresh scan forced.
    private static SavedNetworkSight SavedSight(Context app, WifiManager wifi)
    {
        try
        {
            if (app.CheckSelfPermission(Android.Manifest.Permission.AccessFineLocation) != Android.Content.PM.Permission.Granted)
            {
                return SavedNetworkSight.Unknown;
            }

            var location = (LocationManager)app.GetSystemService(Context.LocationService)!;
            if (!location.IsLocationEnabled)
            {
                return SavedNetworkSight.Unknown;
            }

#pragma warning disable CA1422, CS0618
            var saved = (wifi.ConfiguredNetworks ?? new List<WifiConfiguration>())
                .Select(c => c.Ssid ?? string.Empty).ToList();
#pragma warning restore CA1422, CS0618
            var scanned = (wifi.ScanResults ?? new List<ScanResult>())
                .Select(r => r.Ssid ?? string.Empty).ToList();
            return SavedNetworks.Sight(saved, scanned);
        }
        catch (Exception e)
        {
            HeadLog.Warn(Tag, "Couldn’t look for saved networks, so the hotspot stays off.", e);
            return SavedNetworkSight.Unknown;
        }
    }

    private static int BootCount(Context app) =>
        Android.Provider.Settings.Global.GetInt(app.ContentResolver, "boot_count", 0);

    private static HotspotState Load(ISharedPreferences prefs) => new(
        prefs.GetBoolean(OpenKey, false),
        FromTicks(prefs.GetLong(UnconnectedKey, 0)),
        FromTicks(prefs.GetLong(ClosingKey, 0)));

    private static void Save(ISharedPreferences prefs, HotspotState state) =>
        prefs.Edit()!
            .PutBoolean(OpenKey, state.Open)!
            .PutLong(UnconnectedKey, state.UnconnectedSince?.UtcTicks ?? 0)!
            .PutLong(ClosingKey, state.ClosingSince?.UtcTicks ?? 0)!
            .Apply();

    private static DateTimeOffset? FromTicks(long ticks) =>
        ticks == 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);

    // When only the passing of time will change the answer (the settle time ending, the grace running out),
    // wake once at that moment. A later look replaces the one waiting.
    private static void ScheduleRecheck(Context app, HotspotState state)
    {
        lock (sync)
        {
            if (pendingCheck is not null)
            {
                MainHandler.RemoveCallbacks(pendingCheck);
                pendingCheck = null;
            }

            if (HotspotGate.NextCheck(state) is not { } at)
            {
                return;
            }

            var wait = Math.Max(1000, (long)(at - DateTimeOffset.UtcNow).TotalMilliseconds + 500);
            pendingCheck = new Java.Lang.Runnable(() => Changed(app));
            MainHandler.PostDelayed(pendingCheck, wait);
        }
    }

    private static void RecordHotspotState(Context app, int state)
    {
        lock (sync)
        {
            app.GetSharedPreferences(PrefsName, FileCreationMode.Private)!.Edit()!
                .PutBoolean(ApRunningKey, state is ApEnabling or ApEnabled)!
                .PutInt(BootCountKey, BootCount(app))!
                .Apply();
        }
    }

    private sealed class ChangeReceiver : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (context is null || intent is null)
            {
                return;
            }
            var app = context.ApplicationContext ?? context;
            if (intent.Action == ApStateAction)
            {
                RecordHotspotState(app, intent.GetIntExtra(ApStateExtra, 11));
            }
            Changed(app);
        }
    }

    private sealed class WifiCallback(Context app) : ConnectivityManager.NetworkCallback
    {
        public override void OnAvailable(Network network) => Changed(app);

        public override void OnLost(Network network) => Changed(app);
    }
}
