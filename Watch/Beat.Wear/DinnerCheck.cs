using Android.Content;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The dinner hour's check (P14 E2, W-9.1.3, A28; release E fix round): asks Constitution for tonight on <c>beat/dinner</c> (the phone
/// judges away then, from tonight's plan and the person's calendars), asks <see cref="DinnerCard"/> whether to show the card, and sets
/// the next check. Run from the hour's alarm (<see cref="DinnerCheckReceiver"/>), after today's answer on Today, and after a restart or
/// an update (<see cref="DinnerRearmReceiver"/>). Never asks during a session: the card never comes in one, so the check only waits.
/// The ask is bounded by <see cref="BeatWaits.DinnerCheck"/> and runs off the main thread. With no answer and no hour carried, it sets
/// nothing; an answer with no hour lets the alarm go. It logs the verdict as a word, never the hour. Built, device check pending.
/// </summary>
internal static class DinnerCheck
{
    /// <param name="carried">The hour the alarm carried, or null (Today, a restart, an update).</param>
    public static async Task RunAsync(Context context, BeatDinner? carried)
    {
        DinnerTonight? answer = null;
        DinnerVerdict verdict;
        if (LiveSession.Current is not null)
        {
            // Never in a session (A28): the phone isn't asked, and the hour carried times the next look.
            verdict = DinnerVerdict.InSession;
        }
        else
        {
            answer = await AskAsync(context);
            verdict = DinnerCard.Decide(answer, carried, DateTimeOffset.Now, DinnerAlarm.ShownOn(context), LiveSession.Current is not null, DinnerAlarm.Allowed(context));
            if (verdict == DinnerVerdict.Show && !DinnerAlarm.Show(context))
            {
                verdict = DinnerVerdict.NotAllowed;
            }
        }

        if (verdict is DinnerVerdict.NoAnswer or DinnerVerdict.NotAllowed or DinnerVerdict.Unknown)
        {
            BeatLog.Warn(BeatLogLines.Dinner(verdict));
        }
        else
        {
            BeatLog.Info(BeatLogLines.Dinner(verdict));
        }

        if (DinnerCard.Cancels(answer))
        {
            // The household gave no dinner hour: nothing to wait for until the phone gives one.
            DinnerAlarm.At(context, null, null);
            return;
        }

        // The phone's answer times the next check; with none, the hour the alarm carried does; with neither, nothing is set.
        if (DinnerCard.Timing(answer, carried) is { } known)
        {
            DinnerAlarm.At(context, DinnerCard.After(verdict, known, DateTimeOffset.Now), known);
        }
    }

    private static async Task<DinnerTonight?> AskAsync(Context context)
    {
        try
        {
            return await ConstitutionLink.Shared.AskDinnerAsync(context, BeatWaits.DinnerCheck).WaitAsync(BeatWaits.DinnerCheck);
        }
        catch (TimeoutException)
        {
            // Finding the phone and sending took the whole check: a silent phone, asked again while the hour lasts.
            return null;
        }
    }
}
