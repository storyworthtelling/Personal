using Android.Content;
using Codex.Domain.Calls;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Flyleaf;

/// <summary>
/// Asks Post who is calling when the answer screen opens (round four), under <see cref="CallerBriefContract"/>, and holds
/// the answers in memory for that ring only (<see cref="CallerBriefState"/>): the photo, the last hour's words and the week's
/// summary are never written down. Post absent is ordinary: the screen shows the name alone. The log names the outcome only.
/// </summary>
internal static class CallerBriefCourier
{
    private const string Contract = "caller-brief";
    private static readonly object Gate = new();
    private static CallerBriefState? state;

    /// <summary>What has come back for the ring now showing, or null before any was asked.</summary>
    public static CallerBriefState? State
    {
        get { lock (Gate) { return state; } }
    }

    public static void Ask(Context context, string caller, string? number)
    {
        var requestId = Guid.NewGuid().ToString("N");
        lock (Gate)
        {
            state = CallerBriefState.Asked(requestId, DateTimeOffset.UtcNow);
        }

        var before = ContractCourier.Before(context, CallerBriefContract.PostPackage, CallerBriefContract.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            lock (Gate)
            {
                state = state?.WithSummary(null);
            }
            return;
        }

        try
        {
            var intent = new Intent(CallerBriefContract.RequestAction);
            intent.SetComponent(new ComponentName(CallerBriefContract.PostPackage, CallerBriefContract.RequestReceiver));
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.PutExtra(CallerBriefContract.RequestIdExtra, requestId);
            intent.PutExtra(CallerBriefContract.CallerExtra, caller);
            if (number is not null)
            {
                intent.PutExtra(CallerBriefContract.NumberExtra, number);
            }
            context.SendBroadcast(intent, CallerBriefContract.Permission);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }

    /// <summary>Takes an answer for the ring now showing; one for an earlier ring is dropped.</summary>
    public static void Take(string requestId, Func<CallerBriefState, CallerBriefState> change)
    {
        lock (Gate)
        {
            if (state is { } now && now.RequestId == requestId)
            {
                state = change(now);
            }
        }
    }

    /// <summary>Forgets the ring once its screen closes.</summary>
    public static void Forget()
    {
        lock (Gate)
        {
            state = null;
        }
    }
}
