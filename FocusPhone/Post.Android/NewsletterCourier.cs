using Android.App;
using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Hands each newsletter to Foreword for the next morning's brief, then files it once Foreword says it kept it (Phase 2,
/// release 1). An explicit, ordered broadcast to Foreword's receiver under a signature permission, with a version; the
/// answer comes back to <see cref="Answer"/>. Foreword not installed is ordinary: the newsletter stays in the Mailbox and ages
/// out a week on. A refusal or no answer leaves it waiting to be offered again, and one that has gone on a day becomes a
/// dog-ear (<see cref="NewsletterHandStore"/>). Nothing in a log line but the outcome: the words are the newsletter's.
/// </summary>
internal static class NewsletterCourier
{
    private const string Contract = "newsletters";

    /// <summary>Offers one newsletter. Returns false when it was not sent, so the pass can count it.</summary>
    public static bool Offer(Context context, TimelineItem item, string? senderName, DateTimeOffset now)
    {
        if (NewsletterHandoff.For(item, senderName) is not { } payload)
        {
            return false;
        }

        var before = ContractCourier.Before(context, NewsletterContract.Package, NewsletterContract.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            if (before != ContractSendOutcome.ReceiverAbsent)
            {
                NewsletterHandStore.Record(context, kept: false, now);
            }
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return false;
        }

        try
        {
            var intent = new Intent(NewsletterContract.Action);
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.SetComponent(new ComponentName(NewsletterContract.Package, NewsletterContract.Receiver));
            intent.PutExtra(NewsletterContract.IdExtra, payload.Id);
            intent.PutExtra(NewsletterContract.TitleExtra, payload.Title);
            intent.PutExtra(NewsletterContract.FromExtra, payload.From);
            intent.PutExtra(NewsletterContract.ReceivedExtra, payload.Received.ToUnixTimeMilliseconds());
            intent.PutExtra(NewsletterContract.BodyExtra, payload.Body);
            var app = context.ApplicationContext ?? context;
            context.SendOrderedBroadcast(
                intent,
                NewsletterContract.Permission,
                new Answer(app, item),
                null,
                Result.Canceled,
                null,
                null);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
            return true;
        }
        catch (Exception e)
        {
            NewsletterHandStore.Record(context, kept: false, now);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
            return false;
        }
    }

    /// <summary>Foreword's answer. Kept: the newsletter is filed (a ghost kept, the source delete owed). Anything else: it waits.</summary>
    private sealed class Answer(Context context, TimelineItem item) : BroadcastReceiver
    {
        public override void OnReceive(Context? unused, Intent? intent)
        {
            var now = DateTimeOffset.UtcNow;
            var kept = (int)ResultCode == NewsletterContract.Kept;
            try
            {
                NewsletterHandStore.Record(context, kept, now);
                if (kept)
                {
                    Filing.File(context, item, now);
                }
                HeadLog.Info(LogSources.Contract(Contract), kept ? "newsletters: kept by Foreword, filed" : "newsletters: Foreword didn’t keep it"); // not copy: a log line
            }
            catch (Exception e)
            {
                HeadLog.Warn(LogSources.Contract(Contract), $"newsletters: the answer wasn’t acted on ({e.GetType().Name})"); // not copy: a log line
            }
        }
    }
}
