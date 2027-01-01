using Android.App;
using Android.Content;
using AndroidX.Core.App;
using AndroidX.Core.Graphics.Drawable;
using Codex.Domain.Car;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;

namespace Post;

/// <summary>
/// A text as the car reads it: the conversation Android Auto expects, with a spoken reply and a mark-as-read that open
/// nothing (<see cref="CarReplyReceiver"/>). Android Auto shows no notice that lacks either, so both are always there, and a
/// reply with nowhere to go is said aloud rather than lost. Unheard texts from one correspondence wait in one notice.
/// </summary>
internal static class CarNotices
{
    private const string LostPreferences = "carReplyLost"; // not copy: a preferences file name
    private const string ToKey = "to"; // not copy: a preferences key
    private const string WordsKey = "words"; // not copy: a preferences key
    private const string MayKey = "may"; // not copy: a preferences key
    private const int MostUnheard = 10;

    /// <summary>Makes this arrival one the car reads, when it is one it may; else leaves the phone's own notice as it is.</summary>
    public static void Speak(Context context, NotificationCompat.Builder builder, string threadKey, string title, string sender, TimelineItem arriving)
    {
        var ticks = InTheCar.Ticks(context);
        if (CarTexts.For(arriving, sender, arriving.IsGroup ? title : null, ticks) is not { } text)
        {
            HeadLog.Info(InTheCar.Tag, "CAR a text arrived that isn’t read out"); // not copy: a log line
            return;
        }

        ContactPhotos.Read(context, arriving.ContactKey);
        var photo = ContactPhotos.Known(arriving.ContactKey);
        var from = new AndroidX.Core.App.Person.Builder().SetName(text.Sender)!.SetKey(arriving.ContactKey)!;
        if (photo is not null)
        {
            from.SetIcon(IconCompat.CreateWithBitmap(photo));
            if (text.Group is null)
            {
                builder.SetLargeIcon(photo);
            }
        }

        var style = Unheard(context, threadKey) ?? Conversation();
        if (text.Group is not null)
        {
            style.SetConversationTitle(text.Group);
            style.SetGroupConversation(true);
        }
        style.AddMessage(text.Words, arriving.TimestampUtc.ToUnixTimeMilliseconds(), from.Build());
        Answerable(context, builder, threadKey, text.Group ?? text.Sender, arriving.ExternalConversationId).SetStyle(style);

        InTheCar.Count(context, CarDrive.TextCameUp);
        HeadLog.Info(InTheCar.Tag, $"CAR a text came up; waiting to be heard {style.Messages?.Count ?? 1}"); // not copy: a log line
    }

    /// <summary>Says in the car that a spoken reply didn't go, and keeps its words for the Mailbox's dog-ear.</summary>
    public static void Lost(Context context, string threadKey, LostReply lost, string spoken)
    {
        context.GetSharedPreferences(LostPreferences, FileCreationMode.Private)!.Edit()!
            .PutString(ToKey, lost.To)!.PutString(WordsKey, lost.Words)!.PutBoolean(MayKey, lost.MayHaveGone)!.Commit();

        var style = Conversation();
        style.AddMessage(spoken, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new AndroidX.Core.App.Person.Builder().SetName("Post")!.Build());
        var opens = new Intent(context, typeof(PostActivity)).PutExtra(PostActivity.ExtraOpenContactKey, threadKey);
        var builder = SmsNotifications.Quiet(context)
            .SetContentTitle(lost.To)!
            .SetContentText(spoken)!
            .SetContentIntent(PendingIntent.GetActivity(context, threadKey.GetHashCode(), opens, PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable))!;
        Answerable(context, builder, threadKey, lost.To, null).SetStyle(style);
        NotificationManagerCompat.From(context)!.Notify(threadKey, TextNotices.ThreadNotificationId, builder.Build());
    }

    public static LostReply? TakeLost(Context context)
    {
        var kept = context.GetSharedPreferences(LostPreferences, FileCreationMode.Private)!;
        if (kept.GetString(WordsKey, null) is not { } words)
        {
            return null;
        }
        var lost = new LostReply(kept.GetString(ToKey, null) ?? "them", words, kept.GetBoolean(MayKey, false));
        kept.Edit()!.Clear()!.Apply();
        return lost;
    }

    /// <summary>The notice is done with: heard, or answered.</summary>
    public static void Clear(Context context, string threadKey) =>
        NotificationManagerCompat.From(context)!.Cancel(threadKey, TextNotices.ThreadNotificationId);

    private static NotificationCompat.MessagingStyle Conversation() =>
        new(new AndroidX.Core.App.Person.Builder().SetName("You")!.Build());

    // What the car has up for this correspondence already, its texts not heard yet; the system holds it, so a restart loses nothing.
    private static NotificationCompat.MessagingStyle? Unheard(Context context, string threadKey)
    {
        var up = (context.GetSystemService(Context.NotificationService) as NotificationManager)?.GetActiveNotifications()?
            .FirstOrDefault(active => active.Tag == threadKey && active.Id == TextNotices.ThreadNotificationId)?.Notification;
        var held = up is null ? null : NotificationCompat.MessagingStyle.ExtractMessagingStyleFromNotification(up);
        if (held is null)
        {
            return null;
        }
        var style = Conversation();
        foreach (var message in (held.Messages ?? []).TakeLast(MostUnheard - 1))
        {
            style.AddMessage(message);
        }
        return style;
    }

    private static NotificationCompat.Builder Answerable(
        Context context, NotificationCompat.Builder builder, string threadKey, string to, string? conversationId)
    {
        var words = new AndroidX.Core.App.RemoteInput.Builder(CarReplyReceiver.WordsResult).SetLabel("Reply")!.Build();
        var reply = new NotificationCompat.Action.Builder(Resource.Drawable.glyph_mailbox, "Reply",
                // Mutable, or Android Auto couldn't put the spoken words in it; aimed at Post's own closed receiver.
                CarReplyReceiver.Pending(context, CarReplyReceiver.ReplyAction, threadKey, to, conversationId, PendingIntentFlags.Mutable))
            .SetSemanticAction(NotificationCompat.Action.SemanticActionReply)!
            .SetShowsUserInterface(false)!
            .AddRemoteInput(words)!
            .Build();
        var heard = new NotificationCompat.Action.Builder(Resource.Drawable.glyph_mailbox, "Mark as read",
                CarReplyReceiver.Pending(context, CarReplyReceiver.HeardAction, threadKey, to, conversationId, PendingIntentFlags.Immutable))
            .SetSemanticAction(NotificationCompat.Action.SemanticActionMarkAsRead)!
            .SetShowsUserInterface(false)!
            .Build();
        return builder.AddAction(reply)!.AddInvisibleAction(heard)!;
    }
}
