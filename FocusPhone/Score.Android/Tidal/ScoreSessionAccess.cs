using Android.App;
using Android.Service.Notification;

namespace Score;

/// <summary>
/// Android lets an app see and control another app's playback only while it has notification access, which it grants to a
/// listener service. This is that service and nothing else: it reads no notification. The person turns it on by hand.
/// </summary>
[Service(
    Label = "Score",
    Name = "com.storyworthtelling.focusphone.audio.ScoreSessionAccess",
    Permission = "android.permission.BIND_NOTIFICATION_LISTENER_SERVICE",
    Exported = true)]
[IntentFilter(["android.service.notification.NotificationListenerService"])]
public sealed class ScoreSessionAccess : NotificationListenerService
{
}
