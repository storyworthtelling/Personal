using Android.App;
using Android.Content;
using Codex.Domain.Calls;
using Codex.Ui;
using Storyworthtelling.Diagnostics;

namespace Flyleaf;

/// <summary>
/// Post's two answers to the answer screen's ask (round four): who the caller is, with their photo and the last hour's words,
/// then the week's summary. Only a signed suite app can send them, and an answer for an earlier ring changes nothing.
/// </summary>
[BroadcastReceiver(
    Name = CallerBriefContract.ReplyReceiver,
    Exported = true,
    Enabled = true,
    Permission = CallerBriefContract.Permission)]
[IntentFilter([CallerBriefContract.ReplyAction])]
public class CallerBriefReplyReceiver : BroadcastReceiver
{
    private const string Contract = "caller-brief";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent?.Action != CallerBriefContract.ReplyAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Post may answer in another shape
        }

        var requestId = intent.GetStringExtra(CallerBriefContract.RequestIdExtra);
        if (string.IsNullOrWhiteSpace(requestId))
        {
            return;
        }

        if (intent.GetStringExtra(CallerBriefContract.StageExtra) == CallerBriefContract.StageSummary)
        {
            var summary = intent.GetStringExtra(CallerBriefContract.SummaryExtra);
            CallerBriefCourier.Take(requestId, state => state.WithSummary(summary));
            return;
        }

        var words = intent.GetStringArrayExtra(CallerBriefContract.WordsExtra) ?? [];
        var sentAt = intent.GetLongArrayExtra(CallerBriefContract.SentAtExtra) ?? [];
        var routes = intent.GetStringArrayExtra(CallerBriefContract.RoutesExtra) ?? [];
        var count = Math.Min(words.Length, Math.Min(sentAt.Length, routes.Length));
        var lastHour = Enumerable.Range(0, count)
            .Select(i => new LastHourWords(words[i], DateTimeOffset.FromUnixTimeMilliseconds(sentAt[i]), routes[i]))
            .ToList();
        var week = intent.GetIntExtra(CallerBriefContract.WeekExtra, 0);
        var photo = intent.GetByteArrayExtra(CallerBriefContract.PhotoExtra);
        CallerBriefCourier.Take(requestId, state => state.WithFound(week, lastHour, photo));
    }
}
