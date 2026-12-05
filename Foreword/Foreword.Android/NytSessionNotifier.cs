using Foreword.Domain.Brief;
using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Storyworthtelling.Voice.Health;

namespace Foreword.Android;

/// <summary>
/// Acts on what a morning's articles say about the NYT sign-in. When the session has lapsed it marks the cookie as refused, which brings
/// its row up on Settings, and posts one notification on a high-importance channel: on the locked phone the lockdown silences the
/// alert, and Flyleaf lights the book's bookmark rose for a high-importance channel, which is how it asks to be signed in again. A
/// morning that comes back whole clears both.
/// </summary>
public sealed class NytSessionNotifier(ICredentialHealthSink health) : INytSessionReport
{
    // not copy: a channel id and a notification id, both frozen once a phone has them
    public const string ChannelId = "nyt-sign-in";
    public const int NotificationId = 5101;

    public const string Title = "Sign in to NYT again";
    public const string Text = "The morning brief’s articles are stopping short. Open Settings in Foreword to sign in.";

    public void Report(NytSessionVerdict verdict)
    {
        switch (verdict)
        {
            case NytSessionVerdict.NeedsSignIn:
                health.MarkFailing(CredentialIds.NytCookie, "Articles stopped at the sign-in notice");
                Post();
                break;
            case NytSessionVerdict.SignedIn:
                health.MarkOk(CredentialIds.NytCookie);
                Clear();
                break;
        }
    }

    /// <summary>Takes the notification down, once the sign-in is done or a morning has come back whole.</summary>
    public static void Clear() => Manager()?.Cancel(NotificationId);

    private static void Post()
    {
        var context = global::Android.App.Application.Context;
        var manager = Manager();
        if (manager is null)
        {
            return;
        }

        manager.CreateNotificationChannel(new global::Android.App.NotificationChannel(
            ChannelId, "NYT sign-in", global::Android.App.NotificationImportance.High)
        {
            Description = "Asks you to sign in to NYT again when the session has lapsed.",
        });

        var launch = context.PackageManager?.GetLaunchIntentForPackage(context.PackageName!);
        var open = global::Android.App.PendingIntent.GetActivity(
            context, 0, launch,
            global::Android.App.PendingIntentFlags.Immutable | global::Android.App.PendingIntentFlags.UpdateCurrent);

        var notification = new global::Android.App.Notification.Builder(context, ChannelId)
            .SetContentTitle(Title)!
            .SetContentText(Text)!
            .SetSmallIcon(context.ApplicationInfo!.Icon)!
            .SetContentIntent(open)!
            .SetAutoCancel(true)!
            .SetOnlyAlertOnce(true)!
            .Build()!;
        manager.Notify(NotificationId, notification);
    }

    private static global::Android.App.NotificationManager? Manager() =>
        global::Android.App.Application.Context.GetSystemService(global::Android.Content.Context.NotificationService)
            as global::Android.App.NotificationManager;
}
