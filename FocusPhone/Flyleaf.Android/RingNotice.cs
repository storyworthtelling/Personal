using Android.App;
using Android.Content;
using Codex.Ui;

namespace Flyleaf;

/// <summary>
/// The ring's fallback (§6.5, owner's ruling: relay first, then this): a call notification whose full-screen intent
/// opens the answer screen. Weaker than the relay, since the lockdown's disabled status bar holds back alerts while
/// the phone is in use; on a locked or dark phone Android opens the screen itself. Cancelled when the call ends.
/// Logs say which way it went and whether Android allows full-screen intents, never the caller.
/// </summary>
public static class RingNotice
{
    private const string Tag = "FlyleafCall";
    private const string Channel = "ringing";
    private const int Id = 7316;

    public static void Post(Context context, PendingIntent screen)
    {
        var app = context.ApplicationContext ?? context;
        var manager = (NotificationManager)app.GetSystemService(Context.NotificationService)!;
        if (manager.GetNotificationChannel(Channel) is null)
        {
            manager.CreateNotificationChannel(new NotificationChannel(Channel, "Ringing calls", NotificationImportance.High));
        }
        var allowed = !OperatingSystem.IsAndroidVersionAtLeast(34) || manager.CanUseFullScreenIntent();
        var notification = new Notification.Builder(app, Channel)
            .SetSmallIcon(Resource.Mipmap.appicon)!
            .SetContentTitle("Incoming call")!
            .SetCategory(Notification.CategoryCall)!
            .SetOngoing(true)!
            .SetContentIntent(screen)!
            .SetFullScreenIntent(screen, true)!
            .Build()!;
        try
        {
            manager.Notify(Id, notification);
            HeadLog.Info(Tag, $"RING fallback posted (full-screen {(allowed ? "allowed" : "not allowed")})");
        }
        catch (Java.Lang.SecurityException e)
        {
            HeadLog.Warn(Tag, $"RING fallback refused: {e.GetType().Name}");
        }
    }

    public static void Cancel(Context context) =>
        ((NotificationManager)(context.ApplicationContext ?? context).GetSystemService(Context.NotificationService)!).Cancel(Id);
}
