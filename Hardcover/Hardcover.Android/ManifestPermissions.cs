using Android.App;

// What Hardcover asks the platform for. The device-owner calls need none; these are the rest.
[assembly: UsesPermission(Android.Manifest.Permission.Internet)]
[assembly: UsesPermission(Android.Manifest.Permission.AccessNetworkState)]
// The policy reads every installed package: launchable apps, browsers and other homes.
[assembly: UsesPermission(Android.Manifest.Permission.QueryAllPackages)]
// The hotspot gate's scan (H15), granted by the policy to Hardcover itself from release 3 (PermissionGrantTable).
[assembly: UsesPermission(Android.Manifest.Permission.AccessFineLocation)]
[assembly: UsesPermission(Android.Manifest.Permission.AccessBackgroundLocation)]
// The browser's camera for a page that asks (WebPermissionPlan), and its downloads.
[assembly: UsesPermission(Android.Manifest.Permission.Camera)]
