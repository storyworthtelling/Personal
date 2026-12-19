using Android.App;
using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Carries a bill or statement across to Index, then files it once Index says it placed it on an account (Phase 2,
/// release 1). Post parses, Index consumes.
///
/// An <b>explicit</b>, ordered broadcast naming Index's receiver, guarded by a signature-level permission Index
/// declares: naming the component means nothing else can intercept the money, and the permission means nothing else
/// can send it. Index answers <see cref="IndexHandoff.Kept"/> when it placed the statement; any other answer (no
/// account matched, an Index too old to answer) leaves the mail in the Mailbox to be offered again on the next sync,
/// and a hand-over that has failed for a day (never Index finding no account) becomes a dog-ear (<see cref="IndexHandStore"/>). Index not installed is ordinary.
/// Nothing in a log line but the outcome: the amounts and the sender are the owner's.
/// </summary>
internal static class IndexCourier
{
    private const string Contract = "balance";

    /// <summary>Offers one statement. Returns false when it was not sent, so the pass can count it.</summary>
    public static bool Offer(Context context, TimelineItem item, IndexStatement statement, DateTimeOffset now)
    {
        var before = ContractCourier.Before(context, IndexHandoff.Package, IndexHandoff.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            if (before != ContractSendOutcome.ReceiverAbsent)
            {
                IndexHandStore.Record(context, kept: false, now);
            }
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return false;
        }

        try
        {
            var intent = new Intent(IndexHandoff.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(IndexHandoff.Package, IndexHandoff.Receiver));
            foreach (var (key, value) in IndexHandoff.Extras(statement))
            {
                intent.PutExtra(key, value);
            }

            var app = context.ApplicationContext ?? context;
            context.SendOrderedBroadcast(intent, IndexHandoff.Permission, new Answer(app, item), null, Result.Canceled, null, null);
            // Handed over is all the notice is about: Index not finding an account for it is ordinary, not a failure.
            IndexHandStore.Record(context, kept: true, now);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
            return true;
        }
        catch (Exception e)
        {
            IndexHandStore.Record(context, kept: false, now);
            // The type name only, since a message can carry the payload.
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
            return false;
        }
    }

    /// <summary>Index's answer. Kept: the mail is filed (a ghost kept, the source delete owed). Anything else: it waits.</summary>
    private sealed class Answer(Context context, TimelineItem item) : BroadcastReceiver
    {
        public override void OnReceive(Context? unused, Intent? intent)
        {
            var now = DateTimeOffset.UtcNow;
            var kept = (int)ResultCode == IndexHandoff.Kept;
            try
            {
                if (kept)
                {
                    Filing.File(context, item, now);
                }
                HeadLog.Info(LogSources.Contract(Contract), kept ? "balance: placed by Index, filed" : "balance: Index didn’t place it"); // not copy: a log line
            }
            catch (Exception e)
            {
                HeadLog.Warn(LogSources.Contract(Contract), $"balance: the answer wasn’t acted on ({e.GetType().Name})"); // not copy: a log line
            }
        }
    }
}
