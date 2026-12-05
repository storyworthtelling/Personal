using Android.App;
using Android.Content;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// Texts held during a set, calls through (P14 D3, W-7.1.6, A26), as far as Wear OS lets an app: the watch's own Do Not
/// Disturb, turned to priority while a set runs and put back as the rest begins, decided by <see cref="QuietSets"/>. Beat
/// remembers only that it turned it on (<see cref="WatchIdentity.BeatQuietPreferences"/>, written before the change), so a
/// crash mid-set is put right on the next open. Without the owner's grant it changes nothing and logs that once a process.
/// Runs on the main thread: each step is a quick call to the platform.
/// </summary>
internal static class QuietHold
{
    private static bool saidNoAccess;

    /// <summary>The session moved: into a set (<paramref name="inSet"/>), or out of one, or none is running.</summary>
    public static void Moved(Context context, bool inSet)
    {
        if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
        {
            return;
        }
        var preferences = context.GetSharedPreferences(WatchIdentity.BeatQuietPreferences, FileCreationMode.Private)!;
        var held = preferences.GetBoolean(WatchIdentity.BeatQuietHeldKey, false);
        var filter = manager.CurrentInterruptionFilter switch
        {
            InterruptionFilter.All => QuietFilter.All,
            InterruptionFilter.Priority => QuietFilter.Priority,
            _ => QuietFilter.Other,
        };

        try
        {
            switch (QuietSets.Decide(inSet, manager.IsNotificationPolicyAccessGranted, filter, held))
            {
                case QuietMove.Hold:
                    Remember(preferences, true);
                    manager.SetInterruptionFilter(InterruptionFilter.Priority);
                    BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.QuietHeld));
                    break;
                case QuietMove.NoAccess:
                    if (!saidNoAccess)
                    {
                        saidNoAccess = true;
                        BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.QuietNoAccess));
                    }
                    break;
                case QuietMove.Release:
                    manager.SetInterruptionFilter(InterruptionFilter.All);
                    Remember(preferences, false);
                    BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.QuietReleased));
                    break;
                case QuietMove.Forget:
                    Remember(preferences, false);
                    BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.QuietLeftAlone));
                    break;
            }
        }
        catch (Java.Lang.SecurityException failure)
        {
            // The grant was taken away between the check and the change: nothing changed, and Beat forgets it held anything.
            Remember(preferences, false);
            BeatLog.Quiet("BEAT Do Not Disturb refused the change", failure);
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.QuietRefused));
        }
    }

    private static void Remember(ISharedPreferences preferences, bool held)
    {
        if (!preferences.Edit()!.PutBoolean(WatchIdentity.BeatQuietHeldKey, held)!.Commit())
        {
            BeatLog.Warn("BEAT whether Do Not Disturb is Beat’s could not be written down");
        }
    }
}
