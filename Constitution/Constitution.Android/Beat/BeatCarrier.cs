using Android.Content;
using Codex.Domain.Updates;
using Codex.Ui;
using Constitution.Infrastructure.Beat;
using Constitution.WorkoutsTab;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Updates;

namespace Constitution.Beat;

/// <summary>
/// What Constitution does with each message from Beat on the watch (P14 D2), one at a time, in the shape Score's <c>WaveCarrier</c>
/// gave Wave: it reads the message for the path it came on (<see cref="BeatCodec"/>), asks the pure half what to do
/// (<see cref="BeatTodayPlan"/>, <see cref="BeatSessionIntake"/>), and answers once on the node that asked (<see cref="BeatSend"/>).
/// It logs the contract and the outcome only (<see cref="BeatLogLines"/>): never a workout, an id, a heart rate, a distance, a
/// limit or a date.
///
/// <para>Constitution only answers: it never tells the wrist anything unasked (no push on a plan change, P14 D2's decision; the
/// wrist asks on opening and at the morning's turn). An answer that does not land is counted and dropped; the wrist asks again,
/// and a session stays on the watch until it hears kept.</para>
/// </summary>
internal static class BeatCarrier
{
    private const string Tag = "Beat";  // not copy: a log tag

    // One message at a time: a session heard twice waits for the first, and then finds it kept.
    private static readonly UpdateRunGate OneAtATime = new UpdateRunGate();

    private static readonly BeatReplies Replies = new();

    public static async Task TakeAsync(Context context, string path, string? node, byte[]? bytes, RunDeadline deadline)
    {
        try
        {
            var read = BeatCodec.Decode(path, bytes);
            if (read.Message is not { } message)
            {
                HeadLog.Warn(Tag, BeatLogLines.Receipt(path, read, BeatEnd.Constitution));
                return;
            }

            HeadLog.Info(Tag, BeatLogLines.Receipt(path, read, BeatEnd.Constitution));
            var ran = await OneAtATime.TryRunAsync(() => CarryAsync(context, node, message, deadline), deadline.Cut(DateTimeOffset.UtcNow, BeatReplies.GateWait));
            if (!ran)
            {
                // The one before it held the gate past this one's wait: the wrist asks again.
                HeadLog.Warn(Tag, "BEAT a message from the wrist waited too long for the one before it; the wrist asks again");
            }
        }
        catch (Exception e)
        {
            // A store that would not read, a call that failed, or anything unforeseen: its shape is logged, never its message, and
            // the wrist asks again (a session it sent stays on the watch). Nothing escapes into the listener's wait.
            HeadLog.Quiet(Tag, "BEAT a message from the wrist stopped; the wrist asks again", e);
        }
    }

    private static Task CarryAsync(Context context, string? node, BeatMessage message, RunDeadline deadline) => message switch
    {
        TodayAsk => AnswerTodayAsync(context, node, deadline),
        DinnerAsk => AnswerDinnerAsync(context, node, deadline),
        BeatSession session => KeepAsync(context, node, session, deadline),

        // The phone's own answers arriving back, or anything else: nothing to answer.
        _ => Task.CompletedTask,
    };

    private static async Task AnswerTodayAsync(Context context, string? node, RunDeadline deadline)
    {
        var read = await BeatTodaySource.ReadAsync(context, BeatStore.Of(context), CancellationToken.None);
        if (read.RosterUnread)
        {
            HeadLog.Warn(Tag, "BEAT the household roster couldn’t be read, so the zone limits come from the history alone");
        }

        // Nobody marked as the person this phone delivers for (her phone before its setup, P14 E3) is said as that, ahead of the
        // week that then can't be read. Either way it is not answered, so the wrist keeps what it has and asks again.
        var verdict = BeatTodayVerdict.Of(read.NoOwner, read.Today is not null);
        if (BeatTodayVerdict.LeavesUnanswered(verdict) || read.Today is not { } today)
        {
            HeadLog.Warn(Tag, BeatLogLines.Outcome(WatchIdentity.BeatTodayPath, verdict));
            return;
        }

        HeadLog.Info(Tag, BeatLogLines.Outcome(WatchIdentity.BeatTodayPath, BeatOutcome.Answered));
        if (await LandsAsync(node, WatchIdentity.BeatTodayPath, deadline, wait => SendToday(context, node!, today, wait)))
        {
            HeadLog.Info(Tag, BeatLogLines.Sent(WatchIdentity.BeatTodayPath));
        }
    }

    // The eating-out card's half (P14 E2; its own path since the release E fix round, so today's answer keeps release D's shape):
    // tonight's dinner hour and whether the owner is away for it, home, or couldn't be told, said in the log as a word. The gather
    // never throws, so the ask is always answered; unread and failed are worth the weekly record.
    private static async Task AnswerDinnerAsync(Context context, string? node, RunDeadline deadline)
    {
        var dinner = await BeatDinnerSource.ReadAsync(context, CancellationToken.None);
        if (dinner.Judged is DinnerJudgement.CalendarUnread or DinnerJudgement.Failed)
        {
            HeadLog.Warn(Tag, BeatLogLines.Dinner(dinner.Judged));
        }
        else
        {
            HeadLog.Info(Tag, BeatLogLines.Dinner(dinner.Judged));
        }

        if (await LandsAsync(node, WatchIdentity.BeatDinnerPath, deadline, wait => BeatSend.OnceAsync(context, node!, dinner.Message, wait)))
        {
            HeadLog.Info(Tag, BeatLogLines.Sent(WatchIdentity.BeatDinnerPath));
        }
    }

    private static async Task KeepAsync(Context context, string? node, BeatSession session, RunDeadline deadline)
    {
        var intake = Intake(context);
        var result = intake.Keep(session);

        if (result.Failure is { } failure)
        {
            HeadLog.Quiet(Tag, "BEAT the kept sessions couldn’t be saved", failure);
        }

        if (result.Reply is not { } reply)
        {
            // Not kept, so not answered: the watch holds the session and sends it again.
            Say(true, WatchIdentity.BeatSessionPath, result.Outcome);
            return;
        }

        // Kept is sent straight after the save (release D fix round): it is the one word that lets the watch let go, and Health
        // Connect's writes take only what is left of the turn.
        Say(false, WatchIdentity.BeatSessionPath, result.Outcome);
        if (await LandsAsync(node, WatchIdentity.BeatSessionPath, deadline, wait => SendKept(context, node!, reply, wait)))
        {
            HeadLog.Info(Tag, BeatLogLines.Sent(WatchIdentity.BeatSessionPath));
        }

        if (result.Outcome == BeatOutcome.Kept)
        {
            await WriteAsync(intake, deadline);
        }
    }

    /// <summary>
    /// Writes the kept sessions Health Connect does not have yet, through the one gate the wrist's messages take, so a pass at open or
    /// on the Body worker never races a session arriving. Called when the app opens, after the writes are granted, and by the Body
    /// pass; never throws.
    /// </summary>
    public static async Task WriteWaitingAsync(Context context, RunDeadline deadline)
    {
        try
        {
            var ran = await OneAtATime.TryRunAsync(() => WriteAsync(Intake(context), deadline), deadline.Cut(DateTimeOffset.UtcNow, BeatReplies.GateWait));
            if (!ran)
            {
                HeadLog.Info(Tag, "BEAT the waiting Health Connect writes waited too long for a message from the wrist; tried again later");
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, "BEAT the waiting Health Connect writes stopped; tried again later", e);
        }
    }

    /// <summary>How many kept sessions Health Connect does not have yet (0 when the store can't be read).</summary>
    public static int Waiting(Context context) =>
        BeatStore.Of(context).Load() is KeptSessionsRead.Held held ? held.Sessions.Count(kept => !kept.InHealthConnect) : 0;

    private static BeatSessionIntake Intake(Context context)
    {
        var owner = WorkoutsTabServices.OwnerOf(context);
        var zone = owner?.Zone ?? TimeZoneInfo.Local;
        return new BeatSessionIntake(BeatStore.Of(context), new BeatHealthWriter(context), () => DateTimeOffset.Now, zone, owner?.Person);
    }

    private static async Task WriteAsync(BeatSessionIntake intake, RunDeadline deadline)
    {
        var left = deadline.Cut(DateTimeOffset.UtcNow, BeatReplies.HealthWait * BeatSessionBook.HealthBatch);
        if (left <= TimeSpan.Zero)
        {
            HeadLog.Info(Tag, "BEAT no time was left for Health Connect this turn; the writes wait");
            return;
        }

        using var health = new CancellationTokenSource(left);
        var pass = await intake.WriteWaitingAsync(health.Token);
        if (pass.Failure is { } failure)
        {
            HeadLog.Quiet(Tag, "BEAT the Health Connect marks couldn’t be saved", failure);
        }

        if (pass.Health is { } written)
        {
            // A write that did not land is a problem worth the record; the session is kept all the same and the write waits.
            Say(written != BeatOutcome.HealthWritten, WatchIdentity.BeatSessionPath, written, pass.Written);
        }
    }

    // An outcome line, typed: an outcome and a count are all it can take, so nothing from a session can be passed to the log.
    private static void Say(bool problem, string path, BeatOutcome outcome, int count = 0)
    {
        if (problem)
        {
            HeadLog.Warn(Tag, BeatLogLines.Outcome(path, outcome, count));
        }
        else
        {
            HeadLog.Info(Tag, BeatLogLines.Outcome(path, outcome, count));
        }
    }

    private static Task SendToday(Context context, string node, BeatToday today, TimeSpan wait) => BeatSend.OnceAsync(context, node, today, wait);

    private static Task SendKept(Context context, string node, SessionKept kept, TimeSpan wait) => BeatSend.OnceAsync(context, node, kept, wait);

    // Once, on the node that asked, waited for a bounded time; a miss is counted and dropped, never queued or tried again.
    private static async Task<bool> LandsAsync(string? node, string path, RunDeadline deadline, Func<TimeSpan, Task> send)
    {
        if (string.IsNullOrEmpty(node))
        {
            HeadLog.Warn(Tag, BeatLogLines.Outcome(path, BeatOutcome.Unreached, Replies.Missed()));
            return false;
        }

        try
        {
            await send(deadline.Cut(DateTimeOffset.UtcNow, BeatReplies.ReplyWait));
            Replies.Landed();
            return true;
        }
        catch (Exception e) when (e is Java.Lang.Exception or TimeoutException)
        {
            HeadLog.Warn(Tag, BeatLogLines.NotSent(path, e));
            HeadLog.Warn(Tag, BeatLogLines.Outcome(path, BeatOutcome.Unreached, Replies.Missed()));
            return false;
        }
    }
}
