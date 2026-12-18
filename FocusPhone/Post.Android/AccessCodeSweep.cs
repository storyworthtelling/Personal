using Android.App;
using Android.Content;
using AndroidX.Core.App;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// Deletes one-time access codes ten minutes after they arrive (<see cref="AccessCodes"/>, owner's ruling, Dec 2026).
/// The delete is the Mailbox's own (<see cref="SourceDeletes.Commit"/>: the phone's text store while Post holds the
/// role, Google Messages through the bridge, hidden here otherwise), with no ghost and nothing filed.
///
/// A code arriving arms an alarm for when it comes due (<see cref="Arrived"/>); every 30-minute sync and every Mailbox
/// reload also sweep, so a code whose alarm was lost to a reboot still goes. One line a sweep that deleted anything,
/// counts only (<c>ACCESS CODES n deleted</c>), never the words or the sender.
/// </summary>
internal static class AccessCodeSweep
{
    private const string Source = "AccessCodes";
    private const int AlarmRequestCode = 4417;

    private static readonly object Gate = new();

    // Codes already handed to the delete in this process, so two sweeps a moment apart never delete one twice.
    private static readonly HashSet<string> Handed = new(StringComparer.Ordinal);

    /// <summary>A text has arrived: if it is a code, the alarm is armed for when it comes due.</summary>
    public static void Arrived(Context context, TimelineItem item)
    {
        if (!AccessCodes.IsCode(item))
        {
            return;
        }
        Arm(context, item.TimestampUtc + AccessCodes.Lifetime);
        PostDiagnostics.LogText(Source, "An access code arrived; it goes in ten minutes"); // not copy: a log line
    }

    /// <summary>Deletes every code whose ten minutes are up and arms the alarm for the next. Off the main thread.</summary>
    public static void Run(Context context)
    {
        var app = context.ApplicationContext ?? context;
        try
        {
            lock (Gate)
            {
                var now = DateTimeOffset.UtcNow;
                var texts = Waiting(app);
                var due = AccessCodes.Due(texts, now).Where(item => Handed.Add(item.SourceId)).ToList();
                foreach (var item in due)
                {
                    SourceDeletes.Commit(app, item);
                    NotificationManagerCompat.From(app)!.Cancel(item.ContactKey, TextNotices.ThreadNotificationId);
                }
                if (due.Count > 0)
                {
                    PostDiagnostics.LogInfo(Source, $"ACCESS CODES {due.Count} deleted"); // not copy: a log line
                }
                if (AccessCodes.NextDue(texts, now) is { } next)
                {
                    Arm(app, next);
                }
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Could not sweep the access codes", e);
        }
    }

    // The texts still on the desk: the live tail and the newest page of the cache, less what is hidden or held.
    private static List<TimelineItem> Waiting(Context context)
    {
        var items = MailboxSources.LiveTail(context).Where(item => item.Kind == TimelineItemKind.Message).ToList();
        using var database = TimelineDatabase.Open(context);
        items.AddRange(database.Cache.LoadPage(null, MailboxSources.CachePageSize).Where(item => item.Kind == TimelineItemKind.Message));
        var hidden = database.Hidden.LoadHidden();
        return SourceDeletes.Held.Filter(items.Where(item => !hidden.Contains((item.Kind, item.SourceId))))
            .GroupBy(item => item.SourceId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
    }

    private static void Arm(Context context, DateTimeOffset when)
    {
        var alarms = (AlarmManager?)context.GetSystemService(Context.AlarmService);
        var intent = PendingIntent.GetBroadcast(
            context, AlarmRequestCode, new Intent(context, typeof(AccessCodeAlarmReceiver)),
            PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable)!;
        // Inexact and allowed while idle: a few minutes late in Doze is fine, and it needs no exact-alarm permission.
        alarms?.SetAndAllowWhileIdle(AlarmType.RtcWakeup, when.ToUnixTimeMilliseconds(), intent);
    }
}

/// <summary>The access-code alarm: sweeps the codes that have come due (<see cref="AccessCodeSweep"/>).</summary>
[BroadcastReceiver(
    Name = "com.storyworthtelling.focusphone.communication.AccessCodeAlarmReceiver",
    Exported = false)]
public class AccessCodeAlarmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null)
        {
            return;
        }
        var pending = GoAsync();
        var app = context.ApplicationContext ?? context;
        Task.Run(() =>
        {
            try
            {
                AccessCodeSweep.Run(app);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }
}
