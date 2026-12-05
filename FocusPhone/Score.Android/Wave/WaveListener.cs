using Android.App;
using Android.Content;
using Android.Gms.Wearable;
using Android.OS;
using Codex.Domain.Updates;
using Codex.Infrastructure.Wave;
using Codex.Ui;
using Score.Google;
using Storyworthtelling.Diagnostics;
using Watch.Domain;
using Watch.Domain.Keys;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Score;

/// <summary>
/// Score's ear for Wave on the watch (P14 C1, C2): Play services binds it for a message on the handed-over token's path
/// (<see cref="WatchIdentity.GoogleKeysPath"/>, B3), on every Wave path (<see cref="WatchIdentity.WavePaths"/>) and on the
/// sources path (<see cref="WatchIdentity.WaveSourcePath"/>) and the wrist's log (<see cref="WatchIdentity.WaveLogPath"/>, C4), sent by Wave, which carries Score's package and signature.
/// Each message is taken off Play services' thread and waited for here, so the service and its process stay while it is
/// answered, and never past its turn (<see cref="KeyReplies.TurnWait"/>, <see cref="WaveReplies.TurnWait"/>). Everything
/// it does is <see cref="KeysCarrier"/>'s or <see cref="WaveCarrier"/>'s.
/// </summary>
[Service(Name = WatchIdentity.WaveListenerName, Exported = true)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.GoogleKeysPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveQueuePath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WavePositionPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveRemotePath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveSignalsPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveSettingsPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveLibraryPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveArtPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveSourcePath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.WaveLogPath)]
public sealed class WaveListener : WearableListenerService
{
    private const string Tag = "Wave";  // not copy: a log tag

    public override void OnMessageReceived(IMessageEvent messageEvent)
    {
        var path = messageEvent.Path;
        var context = ApplicationContext ?? this;
        var bytes = messageEvent.GetData();
        var node = messageEvent.SourceNodeId;
        if (string.Equals(path, WatchIdentity.GoogleKeysPath, StringComparison.Ordinal))
        {
            var deadline = new RunDeadline(DateTimeOffset.UtcNow + KeyReplies.TurnWait);
            var turn = Task.Run(() => KeysCarrier.TakeAsync(context, node, bytes, deadline));
            if (Looper.MainLooper?.IsCurrentThread == true)
            {
                // Play services calls a listener on a thread of its own; were it ever the main one, the turn runs on its own.
                return;
            }
            if (!turn.Wait(KeyReplies.TurnWait))
            {
                HeadLog.Warn(Tag, "KEYS an ask from the wrist ran past its turn; it finishes on its own");
            }
            return;
        }

        if (string.Equals(path, WatchIdentity.WaveLogPath, StringComparison.Ordinal))
        {
            WristLogs.Write(bytes);
            return;
        }

        if (path is null || !(WatchIdentity.WavePaths.Contains(path, StringComparer.Ordinal) || path == WatchIdentity.WaveSourcePath))
        {
            return;
        }
        var waveDeadline = new RunDeadline(DateTimeOffset.UtcNow + WaveReplies.TurnWait);
        var waveTurn = Task.Run(() => WaveCarrier.TakeAsync(context, path, node, bytes, waveDeadline));
        if (Looper.MainLooper?.IsCurrentThread == true)
        {
            return;
        }
        if (!waveTurn.Wait(WaveReplies.TurnWait))
        {
            HeadLog.Warn(Tag, "WAVE a message from the wrist ran past its turn; it finishes on its own");
        }
    }
}

/// <summary>
/// The wrist's own log, relayed (P14 C4, the owner's request): each batch through <see cref="WristLogIntake"/>, which refuses a
/// newer or malformed batch and drops any line shaped like an address, a Drive id or a token, and each kept line written into
/// Score's own log under <see cref="LogSources.Wave"/>, so it rides Score's outbox to the weekly loop. Nothing is answered.
/// </summary>
internal static class WristLogs
{
    public static void Write(byte[]? bytes)
    {
        var taken = WristLogIntake.Take(bytes);
        if (taken.Refusal != ContractRefusal.None)
        {
            HeadLog.Warn(LogSources.Wave, WristLogIntake.Refused(taken.Refusal));
            return;
        }
        foreach (var line in taken.Lines)
        {
            if (line.Level == WristLevel.Warn)
            {
                HeadLog.Warn(LogSources.Wave, WristLogIntake.Line(line));
            }
            else
            {
                HeadLog.Info(LogSources.Wave, WristLogIntake.Line(line));
            }
        }
        if (taken.DroppedOnWrist > 0 || taken.Refused > 0)
        {
            HeadLog.Warn(LogSources.Wave, WristLogIntake.Lost(taken.DroppedOnWrist, taken.Refused));
        }
    }
}

/// <summary>
/// What Score does with an ask for a token from the wrist (P14 C1), one at a time: it reads the message on the keys path
/// (<see cref="KeyCodec"/>), asks <see cref="WristKeys"/> whether to answer and how, fetches the read-only Drive token
/// through <see cref="WristTokenSource"/>, and answers once on the node that asked. Every decision is the pure half's. It
/// logs the contract and the outcome only (<see cref="KeyLogLines"/>), never the token; the raw token is held here in memory
/// only, for the one decision that needs it (whether the next ask crossed this one), and never written down.
/// </summary>
internal static class KeysCarrier
{
    private const string Tag = "Wave";  // not copy: a log tag

    private static readonly string Path = WatchIdentity.GoogleKeysPath;

    // One ask at a time, by the gate Flyleaf's update runs and Post's listener use: an ask that crossed another waits for
    // it and is then handed the same token.
    private static readonly UpdateRunGate OneAtATime = new UpdateRunGate();

    private static readonly KeyReplies Replies = new();

    private static Handed? last;

    public static async Task TakeAsync(Context context, string? node, byte[]? bytes, RunDeadline deadline)
    {
        try
        {
            var read = KeyCodec.Decode(Path, bytes);
            HeadLog.Info(Tag, KeyLogLines.Receipt(Path, read, KeyEnd.Phone));
            if (WristKeys.Turn(read) is not KeysAnswer ask)
            {
                return;
            }

            var ran = await OneAtATime.TryRunAsync(() => AnswerAsync(context, node, ask.Scope, deadline), deadline.Cut(DateTimeOffset.UtcNow, KeyReplies.GateWait));
            if (!ran)
            {
                HeadLog.Warn(Tag, "KEYS an ask from the wrist waited past its turn and was dropped");
            }
        }
        catch (Exception e) when (e is Java.Lang.Exception or InvalidOperationException or IOException or TimeoutException)
        {
            HeadLog.Quiet(Tag, "KEYS an ask from the wrist stopped", e);
        }
    }

    private static async Task AnswerAsync(Context context, string? node, TokenScope scope, RunDeadline deadline)
    {
        var now = DateTimeOffset.UtcNow;
        var held = last;
        PhoneFetch fetched;
        switch (WristKeys.Plan(held, now))
        {
            case FetchPlan.Reuse when held is not null:
                fetched = new PhoneFetched(held.Raw, held.FetchedAt);
                break;
            case FetchPlan.ForgetThenFetch when held is not null:
                WristTokenSource.Forget(held.Raw);
                fetched = await FetchAsync(deadline);
                break;
            default:
                fetched = await FetchAsync(deadline);
                break;
        }

        now = DateTimeOffset.UtcNow;
        var answer = WristKeys.Answer(scope, fetched, now);
        if (answer is TokenHandoff && fetched is PhoneFetched handed)
        {
            last = new Handed(handed.Raw, handed.At, now);
        }
        HeadLog.Info(Tag, KeyLogLines.Outcome(Path, WristKeys.Outcome(answer)));
        await SendOnceAsync(context, node, answer, deadline);
    }

    // The platform's fetch, waited for at most its own wait, cut to the turn: one that never answers holds nothing.
    private static async Task<PhoneFetch> FetchAsync(RunDeadline deadline)
    {
        try
        {
            var raw = await WristTokenSource.Fetch().WaitAsync(deadline.Cut(DateTimeOffset.UtcNow, KeyReplies.FetchWait));
            return new PhoneFetched(raw, DateTimeOffset.UtcNow);
        }
        catch (InvalidOperationException e)
        {
            // GoogleSignInRequiredException is one: Google wants the sign-in confirmed, or nobody has signed in to Score.
            HeadLog.Quiet(Tag, "KEYS the phone has no token for the wrist until Score signs in again", e);
            return new PhoneSignIn();
        }
        catch (Exception e) when (e is TimeoutException or IOException or Java.Lang.Exception)
        {
            HeadLog.Quiet(Tag, "KEYS a token for the wrist wouldn’t fetch", e);
            return new PhoneUnfetched();
        }
    }

    // Once, on the node that asked, waited for a bounded time; a miss is counted and dropped, never queued or tried again.
    private static async Task SendOnceAsync(Context context, string? node, KeyMessage answer, RunDeadline deadline)
    {
        if (string.IsNullOrEmpty(node))
        {
            HeadLog.Warn(Tag, "KEYS an ask came from no node, so nothing was answered");
            return;
        }

        try
        {
            await WristSend.OnceAsync(context, node, Path, KeyCodec.Encode(answer), deadline.Cut(DateTimeOffset.UtcNow, KeyReplies.ReplyWait));
            Replies.Landed();
            HeadLog.Info(Tag, KeyLogLines.Sent(Path));
        }
        catch (Exception e) when (e is Java.Lang.Exception or TimeoutException)
        {
            HeadLog.Warn(Tag, KeyLogLines.NotSent(Path, e));
            Replies.Missed();
            HeadLog.Warn(Tag, "KEYS an answer the wrist didn’t take was dropped");
        }
    }
}
