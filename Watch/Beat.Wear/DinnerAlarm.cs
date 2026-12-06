using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The eating-out card's alarm and the card itself (P14 E2, W-9.1.3, A28). The alarm is set at the time <see cref="DinnerCard"/>
/// chose, inexact (<c>SetAndAllowWhileIdle</c>, so Beat asks for no exact-alarm permission), and carries the last known dinner hour
/// in its extras, so a check the phone didn't answer can still be tried again; nothing else of it is written down. The card is
/// silent: its channel has no sound and no buzz and the card is silenced as well; the person sees it on raising the wrist. A tap
/// lets it go and opens nothing (the watch has no route to the phone's "I ate something else" without a new package). The only
/// thing kept on disk is the day it was last shown (<see cref="WatchIdentity.BeatDinnerPreferences"/>), so it comes once a day at
/// most. Built, device check pending.
/// </summary>
internal static class DinnerAlarm
{
    /// <summary>Sets the next check from the phone's answer, or lets go of any alarm when the household has no dinner hour.</summary>
    public static void Schedule(Context context, BeatDinner? dinner)
    {
        var at = DinnerCard.NextCheck(dinner, DateTimeOffset.Now, ShownOn(context));
        At(context, at, dinner);
    }

    /// <summary>Sets the alarm for <paramref name="at"/> carrying <paramref name="dinner"/>, or cancels it when there is no time.</summary>
    public static void At(Context context, DateTimeOffset? at, BeatDinner? dinner)
    {
        if (context.GetSystemService(Context.AlarmService) is not AlarmManager alarms)
        {
            BeatLog.Warn("BEAT the dinner hour’s alarm couldn’t be set: no alarm service");
            return;
        }

        var check = new Intent(context, typeof(DinnerCheckReceiver)).SetAction(WatchIdentity.BeatDinnerCheckAction);
        if (at is not { } when || dinner is null)
        {
            var pending = PendingIntent.GetBroadcast(context, 0, check, PendingIntentFlags.Immutable | PendingIntentFlags.NoCreate);
            if (pending is not null)
            {
                alarms.Cancel(pending);
            }
            return;
        }

        check.PutExtra(WatchIdentity.BeatDinnerAtExtra, (int)dinner.At.ToTimeSpan().TotalMinutes);
        check.PutExtra(WatchIdentity.BeatDinnerLengthExtra, (int)dinner.Length.TotalMinutes);
        var alarm = PendingIntent.GetBroadcast(context, 0, check, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, when.ToUnixTimeMilliseconds(), alarm);
    }

    /// <summary>The dinner hour the alarm carried, so a check with no answer can be tried again; null when it carried none.</summary>
    public static BeatDinner? Carried(Intent intent)
    {
        var at = intent.GetIntExtra(WatchIdentity.BeatDinnerAtExtra, -1);
        var length = intent.GetIntExtra(WatchIdentity.BeatDinnerLengthExtra, -1);
        if (at < 0 || at >= 24 * 60 || length <= 0 || at + length > 24 * 60)
        {
            return null;
        }

        // Away is unknown until the phone answers; the carried hour only times the next try.
        return new BeatDinner(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(at)), TimeSpan.FromMinutes(length), false);
    }

    /// <summary>Whether the watch lets Beat post the card.</summary>
    public static bool Allowed(Context context) => NotificationManagerCompat.From(context).AreNotificationsEnabled();

    /// <summary>Posts the card and remembers today. Never throws: a refusal is logged by its shape.</summary>
    public static bool Show(Context context)
    {
        try
        {
            if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager)
            {
                return false;
            }

            var channel = new NotificationChannel(WatchIdentity.BeatDinnerChannel, BeatWords.DinnerChannel, NotificationImportance.Default);
            channel.SetSound(null, null);
            channel.EnableVibration(false);
            manager.CreateNotificationChannel(channel);

            var tap = PendingIntent.GetBroadcast(
                context, 1, new Intent(context, typeof(DinnerCheckReceiver)).SetAction(WatchIdentity.BeatDinnerTapAction), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            var card = new NotificationCompat.Builder(context, WatchIdentity.BeatDinnerChannel);
            card.SetSmallIcon(Resource.Mipmap.ic_launcher);
            card.SetContentTitle(BeatWords.DinnerTitle);
            card.SetContentText(BeatWords.DinnerText);
            card.SetCategory(NotificationCompat.CategoryReminder);
            card.SetSilent(true);
            card.SetOnlyAlertOnce(true);
            card.SetAutoCancel(true);
            card.SetContentIntent(tap);
            manager.Notify(WatchIdentity.BeatDinnerNotificationId, card.Build());
            Remember(context, DateOnly.FromDateTime(DateTime.Now));
            return true;
        }
        catch (Java.Lang.Exception failure)
        {
            // The platform refused the channel or the card (a permission taken away between the check and the post).
            BeatLog.Quiet("BEAT the eating-out card couldn’t be shown", failure);
            return false;
        }
    }

    /// <summary>The day the card was last shown, or null.</summary>
    public static DateOnly? ShownOn(Context context)
    {
        var said = context.GetSharedPreferences(WatchIdentity.BeatDinnerPreferences, FileCreationMode.Private)!.GetString(WatchIdentity.BeatDinnerShownKey, null);
        return DateOnly.TryParseExact(said, DayFormat, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day : null;
    }

    private const string DayFormat = "yyyy-MM-dd";

    private static void Remember(Context context, DateOnly day)
    {
        var preferences = context.GetSharedPreferences(WatchIdentity.BeatDinnerPreferences, FileCreationMode.Private)!;
        if (!preferences.Edit()!.PutString(WatchIdentity.BeatDinnerShownKey, day.ToString(DayFormat, System.Globalization.CultureInfo.InvariantCulture))!.Commit())
        {
            BeatLog.Warn("BEAT the day the eating-out card was shown couldn’t be written down");
        }
    }
}
