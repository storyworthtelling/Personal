using Android.App;
using Android.Content;
using Codex.Domain.Car;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;
using Watch.Domain.Updates;

namespace Post;

/// <summary>
/// The car's two acts on a text: a spoken reply, sent by the phone's one road (<see cref="TextCourier"/>) to whoever the
/// Mailbox's own reply would go to, and heard, which marks it read here and in Google Messages. Closed to every other app:
/// only the two pending intents Post gives Android Auto reach it. The log says what became of it, never a word or a name.
/// </summary>
[BroadcastReceiver(Name = "com.storyworthtelling.focusphone.communication.CarReplyReceiver", Exported = false)]
public class CarReplyReceiver : BroadcastReceiver
{
    public const string ReplyAction = "com.storyworthtelling.focusphone.communication.CAR_REPLY"; // not copy: an action
    public const string HeardAction = "com.storyworthtelling.focusphone.communication.CAR_HEARD"; // not copy: an action
    public const string WordsResult = "words"; // not copy: the spoken words' name

    private const string ThreadExtra = "thread"; // not copy: an extra
    private const string ToExtra = "to"; // not copy: an extra
    private const string ConversationExtra = "conversation"; // not copy: an extra

    /// <summary>A background broadcast has a minute in all; the rest is for reading, marking and saying what happened.</summary>
    private static readonly TimeSpan Turn = TimeSpan.FromSeconds(40);

    public static PendingIntent Pending(Context context, string action, string threadKey, string to, string? conversationId, PendingIntentFlags flag)
    {
        var intent = new Intent(action).SetClass(context, typeof(CarReplyReceiver))!
            // One intent a correspondence: extras alone wouldn't tell two apart, and a reply would go to the wrong person.
            .SetData(Android.Net.Uri.FromParts("post-car", threadKey, null))!
            .PutExtra(ThreadExtra, threadKey)!
            .PutExtra(ToExtra, to)!
            .PutExtra(ConversationExtra, conversationId)!;
        return PendingIntent.GetBroadcast(context, 0, intent, PendingIntentFlags.UpdateCurrent | flag)!;
    }

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context?.ApplicationContext is not { } app || intent?.GetStringExtra(ThreadExtra) is not { } threadKey)
        {
            return;
        }
        var to = intent.GetStringExtra(ToExtra) ?? string.Empty;
        var conversation = intent.GetStringExtra(ConversationExtra);
        var words = intent.Action == ReplyAction
            ? AndroidX.Core.App.RemoteInput.GetResultsFromIntent(intent)?.GetCharSequence(WordsResult)?.ToString()?.Trim()
            : null;
        if (intent.Action == ReplyAction && string.IsNullOrEmpty(words))
        {
            HeadLog.Warn(InTheCar.Tag, "CAR a reply came with no words"); // not copy: a log line
            return;
        }

        var pending = GoAsync();
        _ = Task.Run(async () =>
        {
            try
            {
                var thread = DashSnapshots.Relay(app).Holding(threadKey);
                if (words is null)
                {
                    Heard(app, threadKey, thread);
                    HeadLog.Info(InTheCar.Tag, "CAR a text was heard"); // not copy: a log line
                }
                else
                {
                    await ReplyAsync(app, threadKey, to, thread, CarReplies.Target(thread, threadKey, conversation), words);
                }
            }
            catch (Exception e)
            {
                HeadLog.Quiet(InTheCar.Tag, "CAR an act on a text failed", e);
                if (words is not null)
                {
                    // Thrown before or during the send: it may have gone, and sending it again isn't Post's to decide.
                    CarNotices.Lost(app, threadKey, new LostReply(to, words, MayHaveGone: true), CarReplies.Spoken(mayHaveGone: true, hadTarget: true));
                }
            }
            finally
            {
                pending?.Finish();
            }
        });
    }

    private static async Task ReplyAsync(Context context, string threadKey, string to, ContactThread? thread, ReplyTarget? target, string words)
    {
        if (target is null)
        {
            HeadLog.Warn(InTheCar.Tag, "CAR a reply had nowhere to go"); // not copy: a log line
            CarNotices.Lost(context, threadKey, new LostReply(to, words, MayHaveGone: false), CarReplies.Spoken(mayHaveGone: false, hadTarget: false));
            return;
        }

        var deadline = new RunDeadline(DateTimeOffset.UtcNow + Turn);
        var bridge = GmBridgeClient.Shared(context);
        if (bridge.IsPaired && !bridge.IsConnected)
        {
            bridge.ConnectIfPaired();
            await DashCarrier.BridgeUpAsync(bridge, deadline);
        }
        var delivery = TextCourier.Deliver(
            context, target.Recipients, target.ConversationId, words, TextSending.FromWrist(), TextCourier.CanSendSms(context), deadline);
        HeadLog.Info(InTheCar.Tag, $"CAR a reply {(delivery.Went ? "went" : delivery.Unsettled ? "may have gone" : "didn’t go")} by {delivery.Path}"); // not copy: a log line
        if (!delivery.Went)
        {
            CarNotices.Lost(context, threadKey, new LostReply(to, words, delivery.Unsettled), CarReplies.Spoken(delivery.Unsettled, hadTarget: true));
            return;
        }

        InTheCar.Count(context, CarDrive.ReplyWent);
        Heard(context, threadKey, thread);
        Syncs.Later(context, SyncMoment.Delay(PostAction.Sent, DogEar.UndoWindow(context)));
    }

    // Read here and in Google Messages, as opening it in the Mailbox does.
    private static void Heard(Context context, string threadKey, ContactThread? thread)
    {
        CarNotices.Clear(context, threadKey);
        if (thread is null)
        {
            return;
        }
        using (var database = TimelineDatabase.Open(context))
        {
            database.ReadState.MarkRead(thread.ContactKey, DateTimeOffset.Now);
        }
        MessagesReadBook.Seen(context, thread.Items);
    }
}
