using Android.App;
using Android.Service.Notification;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Post;

/// <summary>
/// Google Messages' notifications, read for four jobs, and in the car taken down, so Post is the one voice for a text. Each new incoming message becomes
/// Post's own notification and buzz (<see cref="TextAlerts"/>), since Messages' cannot be
/// seen or felt on the locked phone. It is the bridge's doorbell: a
/// Messages notification reconnects the Messages-for-Web bridge if it was down (Android keeps
/// Post's process alive while this listener is bound, which is what lets the bridge stay up
/// without a notification of its own). It is the backup copy of a message caught while the
/// bridge was down — the bridge's own copy outranks it at merge time
/// (NearDuplicateCollapser). And while a pairing waits, it keeps Messages' confirmation
/// notification for the pairing screen, since the lockdown hides the status bar it would
/// otherwise appear in. Listener access is granted during provisioning.
/// </summary>
[Service(
    Name = "com.storyworthtelling.focusphone.communication.MessageBridgeListener",
    Permission = "android.permission.BIND_NOTIFICATION_LISTENER_SERVICE",
    Exported = true)]
[IntentFilter(["android.service.notification.NotificationListenerService"])]
public class MessagesNotificationListener : NotificationListenerService
{
    private const string GoogleMessagesPackage = "com.google.android.apps.messaging";

    public override void OnNotificationPosted(StatusBarNotification? sbn)
    {
        if (sbn?.Notification is null)
        {
            return;
        }
        // Voicemail no longer comes through here. Google Fi's "Voicemails by text" delivers
        // the transcript as an SMS from the caller's own number, which is a durable record
        // in the provider rather than a one-shot Post has to be running to catch — and a
        // notification missed while the phone was off is gone. Capturing both would also
        // put two rows in the timeline for one message.
        // Counted, never read: whichever app tells of a voicemail says where its recording is (Release 2, "find out").
        if (Codex.Domain.Post.VoicemailFindings.IsVoicemailNotice(sbn.Notification.ChannelId, sbn.Notification.Category))
        {
            var words = !string.IsNullOrWhiteSpace(sbn.Notification.Extras?.GetCharSequence(Android.App.Notification.ExtraText)?.ToString());
            VoicemailLook.Notice(this, sbn.Key ?? string.Empty, sbn.PostTime, words);
        }
        if (sbn.PackageName == GoogleMessagesPackage)
        {
            // A Messages notification is the doorbell for the bridge: if it was down, this
            // brings it back, and it delivers the message with its real conversation.
            var bridge = GmBridgeClient.Shared(this);
            bridge.ConnectIfPaired();
            if (!CaptureMessages(sbn) && bridge.IsPairing)
            {
                // Not a message: while a pairing waits, this is Messages asking to confirm it,
                // which the hidden status bar would never show. The pairing screen opens it.
                PairingPrompt.Offer(sbn.Notification.ContentIntent);
            }
        }
    }

    public override void OnListenerConnected()
    {
        base.OnListenerConnected();
        PostDiagnostics.LogText("Notifications", "Notification capture connected");
    }

    // Android unbinds a listener under memory pressure or after a crash, and everything
    // Google Messages notifies until it rebinds never reaches Post — worth a line, since
    // it is one of the ways an RCS message goes missing.
    public override void OnListenerDisconnected()
    {
        base.OnListenerDisconnected();
        PostDiagnostics.LogText("Notifications", "Notification capture disconnected");
    }

    // True when the notification was a conversation's (MessagingStyle), whether or not it held anything new.
    private bool CaptureMessages(StatusBarNotification sbn)
    {
        var style = AndroidX.Core.App.NotificationCompat.MessagingStyle
            .ExtractMessagingStyleFromNotification(sbn.Notification!);
        if (style is null)
        {
            return false;
        }

        // The shortcut id is Messages' own id for the conversation; a group threads on it.
        var notice = new MessagingNotice(
            sbn.Notification!.ShortcutId,
            style.ConversationTitle?.ToString(),
            style.IsGroupConversation,
            style.Messages
                .Select(message => new NoticeMessage(
                    message.Person?.Name?.ToString(), message.Timestamp, message.Text?.ToString(),
                    message.DataMimeType))
                .ToList());
        PostDiagnostics.LogText("Notifications", TextTrail.Notice(notice, DateTimeOffset.UtcNow));
        QuietInTheCar(sbn);

        // A group the bridge has listed is that group, so this copy threads with the bridge's (Phase 2, release 1).
        var bridgeGroup = notice.IsGroup ? BridgeGroup(notice) : null;
        var items = MessagingNoticeMapper.Map(notice, ContactKey, bridgeGroup);
        Cache(items.ToList());
        Alert(notice, items);

        var groupId = items.FirstOrDefault(item => item.IsGroup)?.GroupId;
        if (groupId is not null)
        {
            try
            {
                GroupNameStore.Learn(this, GroupNames.KeyFor(groupId), MessagingNoticeMapper.GroupTitle(notice));
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Notifications", "Could not record a group’s name", e);
            }
        }
        return true;
    }

    // In the car Post takes over from Google Messages (owner's ruling): Android Auto would read both out, and would read a
    // code, spam or a kind left unticked. Messages keeps the message itself. Without Post's own notices nothing would be
    // heard at all, so then Messages' is left up.
    private void QuietInTheCar(StatusBarNotification sbn)
    {
        if (InTheCar.Now(this) && AndroidX.Core.App.NotificationManagerCompat.From(this)!.AreNotificationsEnabled())
        {
            CancelNotification(sbn.Key);
        }
    }

    private BridgeConversation? BridgeGroup(MessagingNotice notice)
    {
        try
        {
            return KnownConversationStore.Load(this).GroupFor(notice.ConversationId, notice.Title);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Notifications", "Could not read the conversations the bridge listed", e);
            return null;
        }
    }

    // Messages' own notification cannot be seen or felt on the locked phone (the status bar
    // is disabled, which silences every app's alerts, and Messages is off the shelf), so a
    // new incoming message here becomes Post's notification and buzz.
    private void Alert(MessagingNotice notice, IReadOnlyList<TimelineItem> items)
    {
        try
        {
            var conversation = TextAlerts.ConversationOf(notice);
            var heardThrough = conversation is null ? null : TextAlertMemory.HeardThrough(this, conversation);
            var alert = TextAlerts.Decide(notice, ContactKey, heardThrough, DateTimeOffset.UtcNow);
            if (alert is null)
            {
                return;
            }
            if (conversation is not null)
            {
                TextAlertMemory.Remember(this, conversation, alert.HeardThrough);
            }
            var latest = items.LastOrDefault(item => item.Incoming && item.TimestampUtc == alert.HeardThrough);
            if (latest is not null && !TextArrivalMemory.Claim(this, latest))
            {
                // The bridge brought this text first and has already buzzed for it.
                PostDiagnostics.LogText("Notifications", "An arriving text was already alerted by the bridge");
            }
            else if (latest is not null)
            {
                SmsNotifications.NotifyIncoming(this, alert, latest);
                PostDiagnostics.LogText("Notifications", $"Alerted for an arriving text; new messages {alert.Count}");
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Notifications", "Could not alert for an arriving text", e);
        }
    }

    private void Cache(List<TimelineItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }
        try
        {
            using var cache = TimelineDatabase.Open(this);
            cache.Cache.Upsert(items);
        }
        catch (Exception e)
        {
            Android.Util.Log.Warn("FocusPhoneComm", $"Could not cache notification items: {e}");
            PostDiagnostics.LogWarning("Notifications", "Could not cache notification items", e);
        }
    }

    /// <summary>
    /// Notifications carry display names, not addresses; a name is first
    /// reverse-resolved to the contact's number so the message threads with
    /// calls and provider texts, else the name itself keys the thread
    /// (merged with contacts at render time).
    /// </summary>
    private string ContactKey(string sender)
    {
        if (!sender.Contains('@') && !sender.Any(char.IsAsciiDigit))
        {
            var number = ContactNameResolver.PhoneForDisplayName(this, sender);
            if (number is not null)
            {
                return number;
            }
        }
        return ContactKeyNormalizer.NormalizeAny(sender);
    }
}
