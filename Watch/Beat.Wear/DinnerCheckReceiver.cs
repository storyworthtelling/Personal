using Android.App;
using Android.Content;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The dinner hour's check (P14 E2, W-9.1.3, A28). At the time <see cref="DinnerCard"/> chose, the alarm reaches this receiver: it
/// asks Constitution for today (the phone judges away then, from tonight's plan and the person's calendars) and asks <see cref="DinnerCard"/> whether to show the card — never while a session runs — then sets
/// the next check. The whole check is bounded by <see cref="BeatWaits.DinnerCheck"/>, off the main thread, inside the receiver's
/// short life (<c>GoAsync</c>). A tap on the card reaches here too and only lets it go. It logs the verdict as a word, never the hour.
/// Built, device check pending.
/// </summary>
[BroadcastReceiver(Name = WatchIdentity.BeatDinnerReceiverName, Exported = false)]
public sealed class DinnerCheckReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }

        if (intent.Action == WatchIdentity.BeatDinnerTapAction)
        {
            // The card goes by itself (auto-cancel); the tap is counted for the weekly log, and nothing opens.
            BeatLog.Info("BEAT the eating-out card was tapped");
            return;
        }

        if (intent.Action != WatchIdentity.BeatDinnerCheckAction)
        {
            return;
        }

        var app = context.ApplicationContext ?? context;
        var carried = DinnerAlarm.Carried(intent);
        var pending = GoAsync();
        Screens.Unwatched(Task.Run(async () =>
        {
            try
            {
                await CheckAsync(app, carried);
            }
            finally
            {
                pending?.Finish();
            }
        }));
    }

    private static async Task CheckAsync(Context context, BeatDinner? carried)
    {
        TodayReply reply;
        try
        {
            reply = await ConstitutionLink.Shared.AskTodayAsync(context, BeatWaits.DinnerCheck).WaitAsync(BeatWaits.DinnerCheck);
        }
        catch (TimeoutException)
        {
            // Finding the phone and sending took the whole check: a silent phone, asked again while the hour lasts.
            reply = new TodayReply(null, BeatTrouble.NoAnswer);
        }

        var now = DateTimeOffset.Now;
        var dinner = reply.Today?.Dinner;
        var verdict = DinnerCard.Decide(dinner, reply.Today is not null, now, DinnerAlarm.ShownOn(context), LiveSession.Current is not null, DinnerAlarm.Allowed(context));
        if (verdict == DinnerVerdict.Show && !DinnerAlarm.Show(context))
        {
            verdict = DinnerVerdict.NotAllowed;
        }

        if (verdict is DinnerVerdict.NoAnswer or DinnerVerdict.NotAllowed)
        {
            BeatLog.Warn(BeatLogLines.Dinner(verdict));
        }
        else
        {
            BeatLog.Info(BeatLogLines.Dinner(verdict));
        }

        // The phone's answer times the next check; with none, the hour the alarm carried does.
        var known = reply.Today is null ? carried : dinner;
        DinnerAlarm.At(context, DinnerCard.After(verdict, known, now), known);
    }
}
