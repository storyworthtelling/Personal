using Android.App;
using Android.Content;
using Android.Content.PM;
using Codex.Ui;
using Constitution.Beat;
using Constitution.Infrastructure.Beat;
using Watch.Domain.Updates;

namespace Constitution.Health;

/// <summary>
/// Beat's four Health Connect writes, asked for in the app (P14 release D fix round). They were declared and never asked for, so
/// every session from the wrist waited for a write Health Connect refused. As the Body signals are, they are asked for through the
/// platform's own permission request, which shows Health Connect's dialog on Android 14 and above; the shell forwards the answer.
/// <see cref="BeatWriteAsk"/> decides: only while a kept session waits, once a run, never over another dialog. When the writes are
/// granted, the waiting sessions are written at once (<see cref="BeatCarrier.WriteWaitingAsync"/>); the Body worker's pass writes
/// them too. Nothing here reads a session's values or logs anything but a plain line. Built, device check pending.
/// </summary>
internal static class BeatWritePermissions
{
    private const string Tag = "Beat";  // not copy: a log tag

    private static int asked;

    /// <summary>When the app opens: write what waits, or ask for the writes it waits for. Runs off the UI thread.</summary>
    public static void OnOpen(Activity activity, bool anotherAskOpen)
    {
        var context = activity.ApplicationContext ?? activity;
        _ = Task.Run(async () =>
        {
            try
            {
                var waiting = BeatCarrier.Waiting(context);
                if (waiting == 0)
                {
                    return;
                }

                var missing = BeatWriteAsk.Missing(permission => context.CheckSelfPermission(permission) == Permission.Granted).ToArray();
                if (missing.Length == 0)
                {
                    await BeatCarrier.WriteWaitingAsync(context, Deadline());
                    return;
                }

                if (BeatWriteAsk.ShouldAsk(waiting, missing, Volatile.Read(ref asked) == 1, anotherAskOpen) && Interlocked.Exchange(ref asked, 1) == 0)
                {
                    HeadLog.Info(Tag, "BEAT Health Connect writes asked for, a session from the watch is waiting");
                    activity.RunOnUiThread(() => activity.RequestPermissions(missing, BeatWriteAsk.RequestCode));
                }
            }
            catch (Exception e)
            {
                // The next open looks again; the shape of what stopped it is the whole report.
                HeadLog.Quiet(Tag, "BEAT the look at the waiting Health Connect writes stopped", e);
            }
        });
    }

    /// <summary>The platform's answer: true when the code was this ask's. Whatever was granted, the waiting sessions are tried.</summary>
    public static bool OnResult(Activity activity, int requestCode, Permission[] grantResults)
    {
        if (requestCode != BeatWriteAsk.RequestCode)
        {
            return false;
        }

        var granted = grantResults.Length > 0 && grantResults.All(result => result == Permission.Granted);
        HeadLog.Info(Tag, granted ? "BEAT Health Connect writes granted" : "BEAT Health Connect writes not all granted");
        var context = activity.ApplicationContext ?? activity;
        _ = Task.Run(() => BeatCarrier.WriteWaitingAsync(context, Deadline()));
        return true;
    }

    private static RunDeadline Deadline() => new(DateTimeOffset.UtcNow + BeatReplies.TurnWait);
}
