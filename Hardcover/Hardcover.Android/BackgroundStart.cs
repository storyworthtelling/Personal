using Android.App;

namespace Hardcover;

/// <summary>
/// Since Android 14 a PendingIntent sent from the background starts nothing unless its sender opts in, and only a
/// sender with the exemption may. Hardcover, the device owner, has it: the locked hand-off and the ring relay (H16)
/// both start an activity this way.
/// </summary>
internal static class BackgroundStart
{
    public static ActivityOptions OptIn(ActivityOptions options)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            var mode = OperatingSystem.IsAndroidVersionAtLeast(36)
                ? BackgroundActivityStartMode.AllowAlways
                : BackgroundActivityStartMode.Allowed;
            options.SetPendingIntentBackgroundActivityStartMode(mode);
        }
        return options;
    }
}
