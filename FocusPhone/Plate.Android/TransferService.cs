using Android.App;
using Android.Content;
using Android.OS;
using Codex.Domain.Policy;
using Codex.Ui;

namespace Plate;

/// <summary>
/// Keeps Plate running while a scan goes to or from Drive or a book's pages are read, so leaving Plate or letting the
/// screen go dark doesn't stop it. It does none of the work: each run holds it (<see cref="Hold"/>), and it goes with
/// the last. Android gives this kind of service six hours a day; past that the work goes on for as long as Plate does.
/// </summary>
[Service(Name = PolicyContext.PlatePackage + ".TransferService", Exported = false,
    ForegroundServiceType = Android.Content.PM.ForegroundService.TypeDataSync)]
public sealed class TransferService : Service
{
    private const int NoticeId = 7204;
    private const string Channel = "plate-transfers"; // not copy: a channel id
    private static readonly TimeSpan MostAwake = TimeSpan.FromHours(6);

    // Both only ever touched on the main thread.
    private static int held;
    private static TransferService? running;

    private PowerManager.WakeLock? awake;
    private int lastStart;

    /// <summary>Holds the service until disposed. From any thread; a refusal by Android is logged and the work goes on without it.</summary>
    public static IDisposable Hold()
    {
        OnMain(() =>
        {
            held++;
            if (held > 1 && running is not null)
            {
                return;
            }
            try
            {
                Application.Context.StartForegroundService(new Intent(Application.Context, typeof(TransferService)));
            }
            catch (Java.Lang.Exception e)
            {
                // Android refuses one asked for from behind other apps.
                HeadLog.Warn("Plate", "TRANSFER can’t be kept running in the background", e);
            }
        });
        return new Held();
    }

    private static void OnMain(Action act) => new Handler(Looper.MainLooper!).Post(act);

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        lastStart = startId;
        try
        {
            // Always, even when the work has ended since: Android closes an app that starts one and doesn't say so.
            StartForeground(NoticeId, Notice(), Android.Content.PM.ForegroundService.TypeDataSync);
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Warn("Plate", "TRANSFER can’t be kept running in the background", e);
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        running = this;
        if (held == 0)
        {
            Stop();
            return StartCommandResult.NotSticky;
        }
        if (awake is null)
        {
            awake = ((PowerManager)GetSystemService(PowerService)!).NewWakeLock(WakeLockFlags.Partial, "plate:transfer")!; // not copy: a lock's tag
            awake.SetReferenceCounted(false);
        }
        awake.Acquire((long)MostAwake.TotalMilliseconds);
        return StartCommandResult.NotSticky;
    }

    // Android 15 and later: the day's six hours are used up, and the service has seconds to go.
    public override void OnTimeout(int startId, Android.Content.PM.ForegroundService fgsType)
    {
        HeadLog.Warn("Plate", "TRANSFER used up Android’s six hours in the background; it goes on while Plate is open");
        Stop();
    }

    public override void OnDestroy()
    {
        LetSleep();
        if (ReferenceEquals(running, this))
        {
            running = null;
        }
        base.OnDestroy();
    }

    private void Stop()
    {
        LetSleep();
        running = null;
        StopForeground(StopForegroundFlags.Remove);
        // Not while a newer start is on its way.
        StopSelfResult(lastStart);
    }

    private void LetSleep()
    {
        if (awake is { IsHeld: true })
        {
            awake.Release();
        }
    }

    private Notification Notice()
    {
        var notices = (NotificationManager)GetSystemService(NotificationService)!;
        notices.CreateNotificationChannel(new NotificationChannel(Channel, "Scans on their way", NotificationImportance.Low));
        var open = PendingIntent.GetActivity(this, 0, new Intent(this, typeof(PlateActivity)), PendingIntentFlags.Immutable);
        return new Notification.Builder(this, Channel)
            .SetSmallIcon(Android.Resource.Drawable.StatNotifySync)!
            .SetContentTitle("Plate is working on a scan")!
            .SetContentIntent(open)!
            .SetOngoing(true)!
            .SetCategory(Notification.CategoryProgress)!
            .Build()!;
    }

    private sealed class Held : IDisposable
    {
        private int let;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref let, 1) == 0)
            {
                OnMain(() =>
                {
                    held--;
                    if (held == 0)
                    {
                        running?.Stop();
                    }
                });
            }
        }
    }
}
