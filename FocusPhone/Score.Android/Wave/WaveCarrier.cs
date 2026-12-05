using Android.Content;
using Codex.Domain.Updates;
using Codex.Infrastructure.Wave;
using Codex.Ui;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Score;

/// <summary>
/// What Score does with each message from Wave on the watch (P14 C2), one at a time, in the shape Post's
/// <c>DashCarrier</c> gave Dash: it reads the message for the path it came on (<see cref="WaveCodec"/>, or
/// <see cref="SourceCodec"/> on the sources path), asks <see cref="WaveInbox"/> what to do with it, carries that out
/// through Score's own stores and its playback service, and answers once on the node that asked. Every decision is the pure
/// half's. It logs the contract and the outcome only (<see cref="WaveLogLines"/>): never a title, a name, an id, a file or
/// an address.
///
/// <para>The watch-unreachable rule (<see cref="WaveReplies"/>): an answer is sent once and waited for a bounded time; one
/// that does not land is counted and dropped, never queued or tried again. Score tells the wrist nothing it did not ask
/// for.</para>
/// </summary>
internal static class WaveCarrier
{
    private const string Tag = "Wave";  // not copy: a log tag

    // One message at a time, by the gate Flyleaf's update runs and Post's listener use: a control heard twice waits for the
    // first, and then finds it in the book, so it is done once.
    private static readonly UpdateRunGate OneAtATime = new UpdateRunGate();

    private static readonly WaveReplies Replies = new();

    // In memory, for the process's life: the newest position report sent or heard, and the controls carried out.
    private static readonly PositionBook Positions = new();
    private static readonly RemoteBook Remotes = new();

    public static async Task TakeAsync(Context context, string path, string? node, byte[]? bytes, RunDeadline deadline)
    {
        try
        {
            bool ran;
            if (path == WatchIdentity.WaveSourcePath)
            {
                var asked = SourceCodec.Decode(path, bytes);
                HeadLog.Info(Tag, WaveLogLines.Receipt(path, asked, WaveEnd.Score));
                if (asked.Message is not SourceAsk ask)
                {
                    // The watch's half arriving at the phone, or refused: nothing to answer.
                    return;
                }
                ran = await OneAtATime.TryRunAsync(() => AnswerSourceAsync(context, node, ask, deadline), deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.GateWait));
            }
            else
            {
                var read = WaveCodec.Decode(path, bytes);
                if (read.Message is not { } message)
                {
                    HeadLog.Warn(Tag, WaveLogLines.Receipt(path, read, WaveEnd.Score));
                    return;
                }
                var routine = WaveLogLines.Routine(message);
                Said(routine, WaveLogLines.Receipt(path, read, WaveEnd.Score));
                ran = await OneAtATime.TryRunAsync(() => CarryAsync(context, node, message, routine, deadline), deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.GateWait));
            }
            if (!ran)
            {
                // The one before it held the gate past this one's wait: the wrist asks again.
                HeadLog.Warn(Tag, WaveLogLines.Outcome(path, WaveOutcome.Busy));
            }
        }
        catch (Exception e)
        {
            // A store that would not read, a call that failed, or anything unforeseen: its shape is logged, never its
            // message, and the wrist asks again. Nothing escapes into the listener's wait (Post's DashCarrier does the same).
            HeadLog.Quiet(Tag, "WAVE a message from the wrist stopped; the wrist asks again", e);
        }
    }

    // The wrist's routine talk (Now playing's five-second ask, the player's reports) is said in logcat only, so the weekly
    // record holds what the owner did and what failed (the release C fix round, finding 8); the rest reaches the record.
    private static void Said(bool routine, string line)
    {
        if (routine)
        {
            Android.Util.Log.Debug(Tag, line);
        }
        else
        {
            HeadLog.Info(Tag, line);
        }
    }

    private static async Task CarryAsync(Context context, string? node, WaveMessage message, bool routine, RunDeadline deadline)
    {
        // The player is asked only for a message that needs it: a hop onto the service's thread, bounded.
        var player = message is PositionAsk or WaveRemote
            ? await ScorePlayers.StateAsync(deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.PlayerWait))
            : null;
        var conditions = new WaveConditions(DateTimeOffset.UtcNow, MusicSettingsStore.ListeningGeniusEnabled);
        var reads = WaveReads.For(context, player);
        switch (WaveInbox.Turn(message, reads, Positions, Remotes, WaveReads.Art(context), conditions))
        {
            case WaveAnswer answer:
                Said(routine, WaveLogLines.Outcome(answer.Path, answer.Outcome, answer.Count));
                await SendAsync(context, node, answer.Path, WaveCodec.Encode(answer.Reply), deadline, routine);
                break;
            case QueueTurn queue:
                await WaveReads.KeepAsync(context, queue, deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.PlayerWait));
                Said(routine, WaveLogLines.Outcome(queue.Path, message is WaveQueue ? WaveOutcome.Merged : WaveOutcome.Answered, queue.Reply.Items.Count));
                await SendAsync(context, node, queue.Path, WaveCodec.Encode(queue.Reply), deadline, routine);
                break;
            case RemoteTurn remote:
                var went = await CarryOutAsync(context, remote, reads, deadline);
                var done = WaveInbox.Carried(remote, went, Remotes);
                switch (done.Outcome)
                {
                    case RemoteOutcome.Done:
                        HeadLog.Info(Tag, WaveLogLines.Outcome(remote.Path, WaveOutcome.Done));
                        break;
                    case RemoteOutcome.Unknown:
                        HeadLog.Info(Tag, WaveLogLines.Outcome(remote.Path, WaveOutcome.Unknown));
                        break;
                    case RemoteOutcome.Nothing:
                        HeadLog.Info(Tag, "WAVE a control from the wrist found nothing on the phone to act on");
                        break;
                    default:
                        HeadLog.Warn(Tag, "WAVE a control from the wrist couldn’t be carried out on the phone");
                        break;
                }
                await SendAsync(context, node, remote.Path, WaveCodec.Encode(done), deadline);
                break;
            case SignalsTurn signals:
                // Through the one history and its one rule: a play is counted once, whichever device heard it first.
                var admission = new ListeningEventStore(context).Append(signals.Events);
                var kept = WaveSignalsIntake.Kept(signals.Signals, admission);
                HeadLog.Info(Tag, WaveLogLines.Outcome(signals.Path, WaveOutcome.Kept, kept.Count));
                await SendAsync(context, node, signals.Path, WaveCodec.Encode(kept), deadline);
                break;
            case ArtTurn art:
                await AnswerArtAsync(context, node, art, deadline);
                break;
            case WaveNoTurn { Outcome: { } outcome } none:
                HeadLog.Info(Tag, WaveLogLines.Outcome(none.Path, outcome));
                break;
        }
    }

    // A control on the phone's player, through the playback service, bounded; a start built from Score's own items. The
    // phone's listening recorder is told of a play handed to the watch, taken up from it, or started here from the wrist.
    private static async Task<bool> CarryOutAsync(Context context, RemoteTurn remote, ScoreReads reads, RunDeadline deadline)
    {
        var left = deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.PlayerWait);
        switch (remote.Plan)
        {
            case ActOnPlayer act:
                var acted = await ScorePlayers.ActAsync(act, left);
                if (acted && act is { Act: PlayerAct.HandToWrist, MediaId: { } handed })
                {
                    ListeningHandoffs.Leave(new Handoff(HandoffKind.HandOver, handed, [], 0, act.Position, DateTimeOffset.UtcNow));
                }
                return acted;
            case StartOnPhone start:
                var library = reads.Library();
                if (WaveReads.Start(context, start, library) is not { } phone)
                {
                    return false;
                }
                // Score need not be open: a start binds its player first, bounded (the release C fix round, finding 4).
                using (WaveRemotes.Wakes(start) ? await ScorePlayers.ConnectAsync(context, left) : null)
                {
                    if (!await ScorePlayers.StartAsync(phone, deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.PlayerWait)))
                    {
                        return false;
                    }
                }
                if (start.Medium == WaveMedium.Music)
                {
                    var kind = start.TakenFromWrist ? HandoffKind.TakeOver : HandoffKind.Begin;
                    ListeningHandoffs.Leave(new Handoff(kind, start.MediaIds[start.Index], WaveReads.Tracks(start, library), start.Index, start.From, DateTimeOffset.UtcNow));
                }
                return true;
            default:
                return false;
        }
    }

    // The sources contract (P14 C2): always answered, from the pure half, which never names a streamed track's whereabouts.
    private static async Task AnswerSourceAsync(Context context, string? node, SourceAsk ask, RunDeadline deadline)
    {
        var answer = WaveInbox.Source(ask, () => WaveReads.Library(context));
        HeadLog.Info(Tag, WaveLogLines.Outcome(WatchIdentity.WaveSourcePath, answer is NoSource ? WaveOutcome.Unknown : WaveOutcome.Answered));
        await SendAsync(context, node, WatchIdentity.WaveSourcePath, SourceCodec.Encode(answer), deadline);
    }

    // A picture read and shrunk (A55), waited for at most its share of the turn; one that will not read or fit is not
    // answered, and the wrist's own wait says so.
    private static async Task AnswerArtAsync(Context context, string? node, ArtTurn art, RunDeadline deadline)
    {
        byte[]? shrunk = null;
        try
        {
            shrunk = await Task.Run(() => WaveArtwork.Shrink(context, art.Picture)).WaitAsync(deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.ArtWait));
        }
        catch (TimeoutException)
        {
            HeadLog.Warn(Tag, "WAVE a picture for the wrist took too long to shrink");
        }

        if (ArtRelay.Answer(art.Ask, shrunk) is not { } answer)
        {
            HeadLog.Warn(Tag, WaveLogLines.Outcome(art.Path, WaveOutcome.Unfetched));
            return;
        }
        HeadLog.Info(Tag, WaveLogLines.Outcome(art.Path, WaveOutcome.Answered, 1));
        await SendAsync(context, node, art.Path, WaveCodec.Encode(answer), deadline);
    }

    // Once, on the node that asked, waited for a bounded time; a miss is counted and dropped, never queued or tried again.
    private static async Task SendAsync(Context context, string? node, string path, byte[] bytes, RunDeadline deadline, bool routine = false)
    {
        if (string.IsNullOrEmpty(node))
        {
            HeadLog.Warn(Tag, WaveLogLines.Outcome(path, WaveOutcome.Unreached, Replies.Missed()));
            return;
        }

        try
        {
            await WristSend.OnceAsync(context, node, path, bytes, deadline.Cut(DateTimeOffset.UtcNow, WaveReplies.ReplyWait));
            Replies.Landed();
            Said(routine, WaveLogLines.Sent(path));
        }
        catch (Exception e) when (e is Java.Lang.Exception or TimeoutException)
        {
            HeadLog.Warn(Tag, WaveLogLines.NotSent(path, e));
            HeadLog.Warn(Tag, WaveLogLines.Outcome(path, WaveOutcome.Unreached, Replies.Missed()));
        }
    }
}
