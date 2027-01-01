using Android;

// As the launcher/DPC, this app must see every installed package: to launch
// the tile targets and app-tray entries (GetLaunchIntentForPackage /
// LauncherApps), and to categorize, quarantine, and suspend arbitrary installs
// (AppCategorizer / PackageWatcher / PolicyManager). Without this, Android 11+
// package-visibility filtering hides all other apps and every tile tap is a
// silent no-op. The suite is sideloaded / device-owner-installed (never on
// Play), so QUERY_ALL_PACKAGES is unrestricted here.
[assembly: UsesPermission(Manifest.Permission.QueryAllPackages)]

// Usage access: which app came to the front and when, for the apps hidden for being opened and closed within ten
// seconds (HiddenForNowWatch), and the time spent in each, for the spines' widths (UsageStatsReader). Declaring it only
// lists Flyleaf under Usage access; the owner allows it there once, since not even a device owner can grant it.
[assembly: UsesPermission(Manifest.Permission.PackageUsageStats)]

// RestrictedBrowserActivity hosts the device's only WebView; without INTERNET
// every page load fails at the network layer with net::ERR_CACHE_MISS.
[assembly: UsesPermission(Manifest.Permission.Internet)]

// The non-admin Settings panel (LauncherSettingsActivity) toggles the radios and
// force-closes a misbehaving app: reading/changing Wi-Fi state, enabling/disabling
// Bluetooth, and killing an app's background processes.
[assembly: UsesPermission(Manifest.Permission.AccessWifiState)]
// The hotspot gate reads whether the phone is connected to a Wi-Fi network (HotspotWatch).
[assembly: UsesPermission(Manifest.Permission.AccessNetworkState)]
// The hotspot gate scans for the owner's saved networks (HotspotWatch); a scan returns nothing without these.
[assembly: UsesPermission(Manifest.Permission.AccessFineLocation)]
[assembly: UsesPermission(Manifest.Permission.AccessBackgroundLocation)]
[assembly: UsesPermission(Manifest.Permission.ChangeWifiState)]
[assembly: UsesPermission(Manifest.Permission.Bluetooth)]
[assembly: UsesPermission(Manifest.Permission.BluetoothAdmin)]
[assembly: UsesPermission(Manifest.Permission.BluetoothConnect)]
[assembly: UsesPermission(Manifest.Permission.KillBackgroundProcesses)]

// Long-press a book -> Uninstall routes to Android's own uninstall confirmation via
// ACTION_UNINSTALL_PACKAGE. That intent is silently dropped unless the caller holds
// REQUEST_DELETE_PACKAGES — which is why the uninstall did "nothing" on device (no
// ActivityNotFoundException was thrown, so the ACTION_DELETE fallback never ran either).
[assembly: UsesPermission(Manifest.Permission.RequestDeletePackages)]

// A page in RestrictedBrowserActivity asking for the camera (a video call, a QR or card photo
// in a browser). A WebView can only be granted what the app itself holds, so the app declares it;
// the owner is asked once at the phone's own prompt when the first page asks.
[assembly: UsesPermission(Manifest.Permission.Camera)]

// Flyleaf's answer screen answers and declines a ringing call through Telecom (Phase 2, release 1); the policy pass
// grants it to Flyleaf as device owner.
[assembly: UsesPermission(Manifest.Permission.AnswerPhoneCalls)]

// The ring's fallback once Hardcover holds the lockdown (H16, §6.5): when Hardcover can't start the answer screen,
// a call notification with a full-screen intent does, at least while the phone is locked or dark.
[assembly: UsesPermission(Manifest.Permission.UseFullScreenIntent)]
[assembly: UsesPermission(Manifest.Permission.PostNotifications)]
