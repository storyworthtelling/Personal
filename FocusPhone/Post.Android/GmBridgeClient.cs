using System.Text.Json;
using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui.Voice;

namespace Post;

/// <summary>
/// Post's side of the Messages-for-Web bridge. Google Messages holds the texting role (so RCS
/// stays on) and Post is a Messages-for-Web client of it on the same phone: pairing, the
/// session, every incoming and outgoing message, history, sending and deleting all go
/// through here.
///
/// <para><b>Staying connected without a notification of its own.</b> The bridge listens only
/// while Post's process is alive. Android keeps it alive while the notification listener is
/// bound, and every Google Messages notification reaches that listener, which calls
/// <see cref="ConnectIfPaired"/> — so a message that arrives while the bridge was down is
/// the thing that brings it back, and the bridge then delivers it with its real sender,
/// group and pictures. The 30-minute sync does the same. No foreground service, no
/// always-on notification (which the lockdown's disabled status bar would hide anyway).</para>
///
/// <para>Every bridge call is network work, so none of it runs on the UI thread: callers use
/// the async members.</para>
///
/// <para>The bridge types come from Codex.GmBridge.Binding, which only exists when
/// gmbridge.aar has been built (CI always builds it first). When it hasn't, GMBRIDGE is
/// undefined and this compiles to a stub that reports "not paired, not connected", so
/// texting falls back to plain SMS and the Google Messages deep link.</para>
/// </summary>
public sealed class GmBridgeClient
{
    private static GmBridgeClient? shared;

    public static GmBridgeClient Shared(Context context) =>
        shared ??= new GmBridgeClient(context.ApplicationContext ?? context);

    private const string Source = "Bridge";
    private const int SyncConversations = 25;
    private const long SyncMessagesPerConversation = 20;

    private readonly Context context;
    // The conversations live in KnownConversationStore, under its own lock: they are touched from
    // bridge callbacks, which can arrive while a connect is still in progress on another thread, so
    // they never wait on the connection lock.
    private readonly object connection = new();
    // The conversations already asked for once this process; one the inbox listing never names
    // (an archived one) is not asked for again on every message.
    private readonly HashSet<string> askedFor = new(StringComparer.Ordinal);

    private GmBridgeClient(Context context)
    {
        this.context = context;
    }

    /// <summary>Raised (on a background thread) for every pairing outcome.</summary>
    public event Action<BridgeEvent>? PairingChanged;

    /// <summary>True once a Google account has been paired (a session exists).</summary>
    public bool IsPaired => !string.IsNullOrEmpty(new AccountStore(context).GmBridgeSession);

    /// <summary>The last connection state the bridge reported, for Settings and the diagnostics export.</summary>
    public BridgeConnectionState LastState { get; private set; } = BridgeConnectionState.Unknown;

    /// <summary>True while a pairing waits for the owner to pick the emoji in Google Messages.</summary>
    public bool IsPairing { get; private set; }

    private void Handle(string json)
    {
        switch (BridgeEvents.Read(json))
        {
            case BridgeMessage message:
                Capture([message]);
                break;
            case BridgeConversation conversation:
                KnownConversationStore.Remember(context, [conversation]);
                break;
            case BridgePaired paired:
                IsPairing = false;
                SaveSession(paired.Session);
                // A new pairing reads the recent history again from the start.
                new AccountStore(context).GmBridgeSyncedThrough = 0;
                PostDiagnostics.LogText(Source, "Paired with Google Messages");
                PairingChanged?.Invoke(paired);
                ReconnectFromSession();
                break;
            case BridgePairFailed failed:
                IsPairing = false;
                PostDiagnostics.LogWarning(Source, $"Pairing did not finish ({failed.Reason}): {failed.Error}");
                PairingChanged?.Invoke(failed);
                break;
            case BridgeSessionChanged changed:
                SaveSession(changed.Session);
                break;
            case BridgeLoggedOut loggedOut:
                // Only pairing again helps; keeping a dead session would retry it forever.
                PostDiagnostics.LogWarning(Source, "The pairing with Google Messages ended: " + loggedOut.Reason);
                Forget();
                new AccountStore(context).GmBridgeSession = null;
                break;
            case BridgeConnection connection:
                LastState = connection.State;
                PostDiagnostics.LogText(Source, $"Connection {connection.State}"
                    + (connection.Error is null ? string.Empty : ": " + connection.Error));
                if (connection.State == BridgeConnectionState.Ready)
                {
                    _ = SyncAsync();
                }
                break;
        }
    }

    private BridgeConversation? Known(string conversationId) =>
        KnownConversationStore.Load(context).Find(conversationId);

    // A message heard before its conversation was threaded as nobody's group, so one group landed
    // twice (Phase 2, release 1): an unknown conversation is asked for before the message is kept.
    private void LearnUnknown(IReadOnlyList<BridgeMessage> messages)
    {
        if (!IsConnected)
        {
            return;
        }
        var unasked = messages
            .Select(message => message.ConversationId)
            .Where(id => Known(id) is null)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        lock (askedFor)
        {
            unasked.RemoveAll(id => !askedFor.Add(id));
        }
        if (unasked.Count == 0)
        {
            return;
        }
        try
        {
            KnownConversationStore.Remember(context, ListConversations(SyncConversations));
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Could not list conversations for a message heard before its conversation", e);
        }
        var unknown = messages.Count(message => Known(message.ConversationId) is null);
        if (unknown > 0)
        {
            PostDiagnostics.LogWarning(Source, $"{unknown} bridge messages kept without their conversation"); // not copy: a log line
        }
    }

    private void Capture(IReadOnlyList<BridgeMessage> messages)
    {
        LearnUnknown(messages);
        var items = messages
            .Select(message => BridgeMessageMapper.Map(message, Known(message.ConversationId)))
            .OfType<TimelineItem>()
            .ToList();
        foreach (var message in messages.Where(m => !m.IsOld && !m.FromMe))
        {
            PostDiagnostics.LogText(Source, "Bridge message; sent "
                + TextTrail.Lag(DateTimeOffset.UtcNow - BridgeTimestamp.ToInstant(message.Timestamp))
                + " before it reached Post");
        }
        if (items.Count == 0)
        {
            return;
        }
        var claimed = new HashSet<string>();
        try
        {
            using var database = TimelineDatabase.Open(context);
            // A text caught from Messages' notification that the owner already filed or deleted comes
            // back here as the bridge's copy: it stays gone, and is deleted in Messages too.
            foreach (var twin in MessagesDeleteBook.Claim(context, items))
            {
                database.Hidden.Hide(twin.Kind, twin.SourceId);
                claimed.Add(twin.SourceId);
            }
            database.Cache.Upsert(items);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Could not keep bridge messages", e);
        }
        if (claimed.Count > 0)
        {
            PostDiagnostics.LogText(Source, $"{claimed.Count} bridge copies of texts already filed or deleted are owed to Messages"); // not copy: a log line
            Task.Run(() => MessagesDeleteBook.Drain(context, this));
        }
        Alert(messages.Where(message => !claimed.Contains(BridgeMessageMapper.SourcePrefix + message.MessageId)).ToList());
    }

    // A text the bridge brings buzzes the phone and the wrist, unless Messages' notification
    // got there first (ArrivalAlerts). Until this, only the notification route alerted, so a
    // text the bridge delivered on time arrived silently whenever the listener was not bound.
    private void Alert(IReadOnlyList<BridgeMessage> messages)
    {
        foreach (var message in messages.Where(m => !m.IsOld && !m.FromMe && !m.Failed))
        {
            try
            {
                var conversation = Known(message.ConversationId);
                if (BridgeMessageMapper.Map(message, conversation) is not { } item
                    || !TextArrivalMemory.Claim(context, item))
                {
                    continue;
                }
                var sender = ContactNameResolver.DisplayName(context, item.ContactKey);
                var groupTitle = item.GroupId is null
                    ? null
                    : GroupNameStore.Load(context).TitleFor(GroupNames.KeyFor(item.GroupId))
                      ?? (conversation?.Name is { } name && !string.IsNullOrWhiteSpace(name) ? name.Trim() : null);
                SmsNotifications.NotifyIncoming(context, ArrivalAlerts.AlertFor(item, sender, groupTitle), item);
                PostDiagnostics.LogText(Source, "Alerted for a text the bridge brought");
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning(Source, "Could not alert for a text the bridge brought", e);
            }
        }
    }

    private void SaveSession(string session)
    {
        var account = new AccountStore(context);
        account.GmBridgeSession = session;
        _ = PublishSessionAsync(account);
    }

    // The session rides the shared vault beside the mail credentials, so a reset phone
    // restores it rather than pairing again. Best-effort: the next save carries it.
    private static async Task PublishSessionAsync(AccountStore account)
    {
        try
        {
            var access = new SecretsVaultAccess(MailAccess.Account().GetAccessToken, "Post");
            await access.Service.PublishAsync(vault => vault with
            {
                Gmail = vault.Gmail with { BridgeSession = account.GmBridgeSession ?? string.Empty },
            }, CancellationToken.None);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Could not back the bridge session up to the vault", e);
        }
    }

    // Brings the history in: the recent conversations, and the latest messages of every one
    // that has moved since the last sync. Events carry everything new while connected; this
    // covers what arrived while the bridge was down.
    public Task SyncAsync() => Task.Run(() =>
    {
        if (!IsConnected)
        {
            return;
        }
        try
        {
            var account = new AccountStore(context);
            var since = account.GmBridgeSyncedThrough;
            var listed = ListConversations(SyncConversations);
            KnownConversationStore.Remember(context, listed);
            var moved = BridgeSync.Moved(listed, since);
            foreach (var conversation in moved.Conversations)
            {
                Capture(FetchMessages(conversation.ConversationId, SyncMessagesPerConversation));
            }
            account.GmBridgeSyncedThrough = moved.Through;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Bridge sync failed", e);
        }
        // Every connect carries out what Post owes Messages: deletes and reads made while the bridge was down.
        MessagesDeleteBook.Drain(context, this);
        MessagesReadBook.Drain(context, this);
    });

#if GMBRIDGE
    private global::Gmbridge.Bridge? bridge;

    public bool IsConnected => bridge?.IsConnected ?? false;

    /// <summary>Connects on the saved session, off the calling thread. Safe to call often.</summary>
    public void ConnectIfPaired() => Task.Run(() =>
    {
        lock (connection)
        {
            if (IsPairing || bridge?.IsConnected == true)
            {
                return;
            }
            var session = new AccountStore(context).GmBridgeSession;
            if (string.IsNullOrEmpty(session))
            {
                return;
            }
            try
            {
                bridge?.Disconnect();
                bridge = global::Gmbridge.Gmbridge.NewBridge(session, new EventProxy(this));
                bridge!.Connect();
                PostDiagnostics.LogText(Source, "Bridge connected");
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning(Source, "Bridge connect failed", e);
            }
        }
    });

    /// <summary>
    /// Begins pairing with the Google account whose sign-in cookies are given (from Post's own
    /// sign-in page). Blocks on the network, so call it off the UI thread. Returns the emoji to
    /// pick in Google Messages; the outcome arrives through <see cref="PairingChanged"/>.
    /// </summary>
    public string StartPairing(string cookiesJson, string botGuardJson)
    {
        lock (connection)
        {
            bridge?.Disconnect();
            bridge = global::Gmbridge.Gmbridge.NewBridge(string.Empty, new EventProxy(this));
            IsPairing = true;
            try
            {
                return bridge!.StartGoogleAccountPairing(cookiesJson, botGuardJson) ?? string.Empty;
            }
            catch
            {
                IsPairing = false;
                throw;
            }
        }
    }

    /// <summary>
    /// libgm's script that makes Google's security-check token in the sign-in page
    /// (<see cref="BotGuardMint"/>); it comes from the bridge so it always matches its libgm.
    /// </summary>
    public static string BotGuardScript() => global::Gmbridge.Gmbridge.BotGuardScript() ?? string.Empty;

    public void CancelPairing()
    {
        IsPairing = false;
        bridge?.CancelPairing();
    }

    private void ReconnectFromSession()
    {
        lock (connection)
        {
            bridge = null;
        }
        ConnectIfPaired();
    }

    private void Forget()
    {
        lock (connection)
        {
            bridge?.Disconnect();
            bridge = null;
        }
    }

    /// <summary>
    /// Takes the active Messages-for-Web session back when another browser took it. Called
    /// when Post comes to the front, never in the background, so a browser the owner is
    /// using elsewhere is not fought over.
    /// </summary>
    public void TakeOverIfInactive()
    {
        if (LastState != BridgeConnectionState.Inactive)
        {
            ConnectIfPaired();
            return;
        }
        Task.Run(() =>
        {
            try
            {
                bridge?.TakeOver();
                LastState = BridgeConnectionState.Active;
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning(Source, "Could not take the Messages session back", e);
            }
        });
    }

    /// <summary>The conversation with these numbers, found or created by Messages. Network; off the UI thread.</summary>
    public string? FindOrStartConversation(IReadOnlyList<string> numbers)
    {
        if (!IsConnected || numbers.Count == 0)
        {
            return null;
        }
        try
        {
            var json = bridge!.StartConversation(JsonSerializer.Serialize(numbers), string.Empty);
            if (BridgeEvents.Read(json ?? string.Empty) is BridgeConversation conversation)
            {
                KnownConversationStore.Remember(context, [conversation]);
                return conversation.ConversationId;
            }
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, $"Could not start a conversation with {numbers.Count} number(s)", e);
        }
        return null;
    }

    /// <summary>Sends text into a conversation. Network; off the UI thread. False if it did not go.</summary>
    public bool TrySend(string conversationId, string text)
    {
        if (!IsConnected)
        {
            return false;
        }
        try
        {
            bridge!.SendText(conversationId, text);
            return true;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Bridge text send failed", e);
            return false;
        }
    }

    /// <summary>Sends a picture or file into a conversation. Network; off the UI thread.</summary>
    public bool TrySendMedia(string conversationId, byte[] data, string fileName, string mime)
    {
        if (!IsConnected)
        {
            return false;
        }
        try
        {
            bridge!.SendMedia(conversationId, data, fileName, mime);
            return true;
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Bridge media send failed", e);
            return false;
        }
    }

    /// <summary>
    /// Deletes a message in Google Messages (and so on the phone). Logs nothing: the caller says it once —
    /// the filing retry at its own throttle, the Mailbox's delete in its one line — since a line here on
    /// every failure buried the log under the half-hourly retry.
    /// </summary>
    public BridgeDeleteResult TryDelete(string messageId)
    {
        if (!IsConnected)
        {
            return BridgeDeleteResult.NotConnected;
        }
        try
        {
            bridge!.DeleteMessage(messageId);
            return BridgeDeleteResult.Deleted;
        }
        catch (Exception)
        {
            return BridgeDeleteResult.Refused;
        }
    }

    /// <summary>
    /// Marks a conversation read in Google Messages through one message; Messages sends the read
    /// receipt if its own settings say to. Logs nothing: the read book says each pass once.
    /// </summary>
    public MessagesReadOutcome TryMarkRead(string conversationId, string messageId)
    {
        if (!IsConnected)
        {
            return MessagesReadOutcome.NotConnected;
        }
        try
        {
            bridge!.MarkRead(conversationId, messageId);
            return MessagesReadOutcome.Marked;
        }
        catch (Exception)
        {
            return MessagesReadOutcome.Refused;
        }
    }

    /// <summary>Downloads and decrypts an attachment. Network; off the UI thread.</summary>
    public byte[]? DownloadMedia(string mediaId, string key)
    {
        if (!IsConnected)
        {
            return null;
        }
        try
        {
            return bridge!.DownloadMedia(mediaId, key);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning(Source, "Bridge media download failed", e);
            return null;
        }
    }

    private IReadOnlyList<BridgeConversation> ListConversations(int count) =>
        BridgeEvents.ReadConversations(bridge?.ListConversations(count) ?? "[]");

    private IReadOnlyList<BridgeMessage> FetchMessages(string conversationId, long count) =>
        BridgeEvents.ReadMessages(bridge?.FetchMessages(conversationId, count) ?? "[]");

    // The Java-facing callback; forwards every bridge event JSON to Handle.
    private sealed class EventProxy : Java.Lang.Object, global::Gmbridge.IEventHandler
    {
        private readonly GmBridgeClient owner;

        public EventProxy(GmBridgeClient owner)
        {
            this.owner = owner;
        }

        public void OnEvent(string? eventJson)
        {
            if (eventJson is null)
            {
                return;
            }
            try
            {
                owner.Handle(eventJson);
            }
            catch (Exception e)
            {
                // An exception thrown back into Go would take the bridge down with it.
                PostDiagnostics.LogWarning(Source, "A bridge event could not be handled", e);
            }
        }
    }
#else
    public bool IsConnected => false;

    public void ConnectIfPaired()
    {
    }

    public static string BotGuardScript() => string.Empty;

    public string StartPairing(string cookiesJson, string botGuardJson) =>
        throw new InvalidOperationException("This build of Post has no Messages bridge (gmbridge.aar was not built).");

    public void CancelPairing()
    {
    }

    private void ReconnectFromSession()
    {
    }

    private void Forget()
    {
    }

    public void TakeOverIfInactive()
    {
    }

    public string? FindOrStartConversation(IReadOnlyList<string> numbers) => null;

    public bool TrySend(string conversationId, string text) => false;

    public bool TrySendMedia(string conversationId, byte[] data, string fileName, string mime) => false;

    public BridgeDeleteResult TryDelete(string messageId) => BridgeDeleteResult.NotConnected;

    public MessagesReadOutcome TryMarkRead(string conversationId, string messageId) => MessagesReadOutcome.NotConnected;

    public byte[]? DownloadMedia(string mediaId, string key) => null;

    private IReadOnlyList<BridgeConversation> ListConversations(int count) => [];

    private IReadOnlyList<BridgeMessage> FetchMessages(string conversationId, long count) => [];
#endif
}
