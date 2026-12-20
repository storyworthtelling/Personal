using Android.App;
using Android.Content;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Hands a message the owner turned into a task or a chore to Foreword (Release 2, the owner's approved boards 8 and 9). An
/// explicit, ordered broadcast to Foreword's receiver under a signature permission, with a version; the answer comes back to
/// the callback: true when Foreword kept it. Foreword not installed answers false at once.
/// Nothing in a log line but the outcome: the words are the owner's.
/// </summary>
internal static class MessageWorkCourier
{
    private const string Contract = "post-work";

    /// <summary>The outcome before anything was sent, when the send could not happen; null once it was sent.</summary>
    public static ContractSendOutcome? Send(Context context, MessageWorkPayload payload, Action<bool> answered)
    {
        var before = ContractCourier.Before(context, MessageWorkContract.Package, MessageWorkContract.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return before;
        }

        try
        {
            var intent = new Intent(MessageWorkContract.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(MessageWorkContract.Package, MessageWorkContract.Receiver));
            intent.PutExtra(MessageWorkContract.IdExtra, payload.Id);
            intent.PutExtra(MessageWorkContract.KindExtra, payload.Kind);
            intent.PutExtra(MessageWorkContract.TitleExtra, payload.Title);
            if (payload.Day is { } day)
            {
                intent.PutExtra(MessageWorkContract.DayExtra, day);
            }
            if (payload.Band is { } band)
            {
                intent.PutExtra(MessageWorkContract.BandExtra, band);
            }
            if (payload.Minutes is { } minutes)
            {
                intent.PutExtra(MessageWorkContract.MinutesExtra, minutes);
            }

            context.SendOrderedBroadcast(intent, MessageWorkContract.Permission, new Answer(answered), null, Result.Canceled, null, null);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
            return null;
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
            return ContractSendOutcome.Failed;
        }
    }

    private sealed class Answer(Action<bool> answered) : BroadcastReceiver
    {
        public override void OnReceive(Context? unused, Intent? intent)
        {
            var kept = (int)ResultCode == MessageWorkContract.Kept;
            HeadLog.Info(LogSources.Contract(Contract), kept ? "post-work: kept by Foreword" : "post-work: Foreword didn’t keep it"); // not copy: a log line
            answered(kept);
        }
    }
}
