using Android;
using Android.App;

// The house's things are asked over the Wi-Fi, and the vault and the weekly logs go to Drive.
[assembly: UsesPermission(Manifest.Permission.Internet)]
[assembly: UsesPermission(Manifest.Permission.AccessNetworkState)]

// Some makers' things announce themselves to everybody on the Wi-Fi, which a phone ignores unless it is asked to listen.
[assembly: UsesPermission(Manifest.Permission.AccessWifiState)]
[assembly: UsesPermission(Manifest.Permission.ChangeWifiMulticastState)]
