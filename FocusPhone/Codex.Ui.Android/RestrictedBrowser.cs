using Android.App.Admin;
using Android.Content;
using Codex.Domain.Policy;

namespace Codex.Ui;

/// <summary>
/// The one place a head names the suite's restricted browser (release 3): whichever app holds the lockdown, asked of
/// the platform, which knows the device owner without either app's help. Every link the suite hands out goes here.
/// </summary>
public static class RestrictedBrowser
{
    public static ComponentName Component(Context context)
    {
        var (package, activity) = RestrictedBrowserHandoff.For(HardcoverHolds(context));
        return new ComponentName(package, activity);
    }

    private static bool HardcoverHolds(Context context)
    {
        try
        {
            var dpm = (DevicePolicyManager?)context.GetSystemService(Context.DevicePolicyService);
            return dpm?.IsDeviceOwnerApp(RestrictedBrowserHandoff.HardcoverPackage) ?? false;
        }
        catch (Java.Lang.SecurityException)
        {
            return false;
        }
    }
}
