using Android.App;
using Android.Content;
using Watch.Domain;
using Watch.Domain.Dash;

namespace Dash.Wear;

/// <summary>
/// Dash's own notice for a text that arrived (Phase 2, release 1: Dash owns an actionable notification, not Post's mirrored
/// one, which Post now keeps on the phone). Post's arrival names only the correspondence, so People waiting is asked for its
/// name and line (bounded, off the main thread); the notice is posted on Dash's own silent channel, since the wrist buzzes
/// by the plan (<see cref="TextArrivals"/>), tagged by the correspondence so the next text replaces the last. A tap opens
/// the conversation, and Reply (or Reply to all) opens the reply; an unnamed one opens People waiting and offers no reply.
/// Never throws: a refusal is logged by its shape, and the text is on People waiting all the same.
/// </summary>
internal static class ArrivalNotices
{
    /// <summary>How long the notice may wait for People waiting's answer, all told.</summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    public static void Show(Context context, DashArrived arrived)
    {
        try
        {
            if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager || !manager.AreNotificationsEnabled())
            {
                DashLog.Warn("DASH a text arrived but the watch may not show Dash’s notices");
                return;
            }

            var notice = ArrivalNotice.For(arrived, People(context));
            var channel = new NotificationChannel(WatchIdentity.DashTextsChannel, DashWords.TextsChannel, NotificationImportance.High);
            channel.SetSound(null, null);
            channel.EnableVibration(false);
            manager.CreateNotificationChannel(channel);

            var request = notice.Key.GetHashCode(StringComparison.Ordinal);
            var opens = notice.Named
                ? ConversationActivity.For(context, notice.Key, notice.Title, notice.Group)
                : PeopleActivity.For(context);
            opens.AddFlags(ActivityFlags.NewTask);
            var card = new Notification.Builder(context, WatchIdentity.DashTextsChannel)
                .SetSmallIcon(Resource.Mipmap.ic_launcher)!
                .SetContentTitle(notice.Title)!
                .SetCategory(Notification.CategoryMessage)!
                .SetOnlyAlertOnce(true)!
                .SetAutoCancel(true)!
                .SetContentIntent(PendingIntent.GetActivity(context, request, opens, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent))!;
            if (notice.Line is { } line)
            {
                card.SetContentText(line);
                card.SetStyle(new Notification.BigTextStyle().BigText(line));
            }
            if (notice.ReplyLabel is { } label)
            {
                var reply = ReplyActivity.For(context, notice.Key, notice.Title).AddFlags(ActivityFlags.NewTask);
                var replying = PendingIntent.GetActivity(context, request + 1, reply, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
                card.AddAction(new Notification.Action.Builder(Android.Graphics.Drawables.Icon.CreateWithResource(context, Resource.Mipmap.ic_launcher), label, replying).Build());
            }
            manager.Notify(notice.Key, WatchIdentity.DashTextNotificationId, card.Build());
        }
        catch (Java.Lang.Exception failure)
        {
            // A permission taken away between the check and the post, or the platform refusing the channel.
            DashLog.Quiet("DASH a text arrived but its notice couldn’t be shown", failure);
        }
    }

    /// <summary>Clears a correspondence's notice, as its conversation opens.</summary>
    public static void Clear(Context context, string key)
    {
        try
        {
            (context.GetSystemService(Context.NotificationService) as NotificationManager)?.Cancel(key, WatchIdentity.DashTextNotificationId);
        }
        catch (Java.Lang.Exception failure)
        {
            DashLog.Quiet("DASH a text’s notice couldn’t be cleared", failure);
        }
    }

    // People waiting as Post answers it, or null when it can't be asked or didn't answer in time.
    private static IReadOnlyList<DashPerson>? People(Context context)
    {
        try
        {
            var reply = Task.Run(() => PostLink.Shared.AskAsync(context, new DashPeopleAsk())).WaitAsync(Wait).GetAwaiter().GetResult();
            return (reply.Answer as DashPeople)?.People;
        }
        catch (Exception failure)
        {
            DashLog.Quiet("DASH a text’s notice went unnamed", failure);
            return null;
        }
    }
}
