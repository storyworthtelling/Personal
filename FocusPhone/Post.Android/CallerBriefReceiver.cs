using Android.App;
using Android.Content;
using Android.Provider;
using Codex.Domain.Calls;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Post;
using Codex.Infrastructure.Storage;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;

namespace Post;

/// <summary>
/// Flyleaf's answer screen asks who is calling (Phase 2, release 1, round four, the owner's approved layout). Post answers
/// twice under <see cref="CallerBriefContract"/>: at once with the caller's photo and their exact words from the last hour,
/// then with a short summary of the week's correspondence, filed messages included, written by Claude's fast tier. Only a
/// signed suite app can ask or hear the answer. The log says counts only (<see cref="CallerBrief.Line"/>), never a name or a word.
/// </summary>
[BroadcastReceiver(
    Name = CallerBriefContract.RequestReceiver,
    Exported = true,
    Enabled = true,
    Permission = CallerBriefContract.Permission)]
[IntentFilter([CallerBriefContract.RequestAction])]
public class CallerBriefReceiver : BroadcastReceiver
{
    private const string Contract = "caller-brief";
    private const int CachePages = 6;

    /// <summary>How long the summary may take: the call is ringing, and a background broadcast has a minute in all.</summary>
    private static readonly TimeSpan SummaryBudget = TimeSpan.FromSeconds(25);

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != CallerBriefContract.RequestAction)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Flyleaf may ask for something else
        }

        var requestId = intent.GetStringExtra(CallerBriefContract.RequestIdExtra);
        var caller = intent.GetStringExtra(CallerBriefContract.CallerExtra) ?? string.Empty;
        var number = intent.GetStringExtra(CallerBriefContract.NumberExtra);
        if (string.IsNullOrWhiteSpace(requestId))
        {
            return;
        }

        // GoAsync keeps the process alive until both answers are sent: a bare continuation would not outlive the broadcast.
        var pending = GoAsync();
        var app = context.ApplicationContext!;
        Task.Run(() => AnswerAsync(app, requestId, caller, number, pending));
    }

    private static async Task AnswerAsync(Context context, string requestId, string caller, string? number, PendingResult? pending)
    {
        try
        {
            var now = DateTimeOffset.UtcNow;
            var phone = !string.IsNullOrWhiteSpace(number) ? ContactKeyNormalizer.NormalizePhone(number)
                : string.IsNullOrWhiteSpace(caller) ? null
                : ContactNameResolver.PhoneForDisplayName(context, caller);
            if (phone is null)
            {
                Reply(context, requestId, CallerBriefContract.StageFound, null, [], 0, null);
                HeadLog.Info(LogSources.Contract(Contract), CallerBrief.Line(false, 0, 0, CallerBriefOutcome.None, false));
                return;
            }

            var week = Gather(context, phone, now);
            var lastHour = CallerBrief.LastHour(week, now);
            var photo = Photo(context, phone);
            Reply(context, requestId, CallerBriefContract.StageFound, photo, lastHour, week.Count, null);

            var name = string.IsNullOrWhiteSpace(caller) ? ContactNameResolver.DisplayName(context, phone) : caller;
            var (summary, outcome) = await SummariseAsync(name, week, now);
            Reply(context, requestId, CallerBriefContract.StageSummary, null, [], week.Count, summary);
            HeadLog.Info(LogSources.Contract(Contract), CallerBrief.Line(true, week.Count, lastHour.Count, outcome, photo is not null));
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Contract, "The caller brief failed", e);
        }
        finally
        {
            pending?.Finish();
        }
    }

    // What the Mailbox holds and what was filed, matched as the Mailbox merges a person.
    private static IReadOnlyList<CallerMessage> Gather(Context context, string phone, DateTimeOffset now)
    {
        using var database = TimelineDatabase.Open(context);
        var resolver = ContactAssociations.BuildResolver(context, database.IdentityLinks);
        var thread = resolver.ResolveThreadKey(phone);
        var since = now - CallerBrief.Week;

        var live = new List<TimelineItem>(MailboxSources.LiveTail(context));
        TimelinePosition? after = null;
        for (var page = 0; page < CachePages; page++)
        {
            var items = database.Cache.LoadPage(after, MailboxSources.CachePageSize);
            live.AddRange(items);
            if (items.Count < MailboxSources.CachePageSize || items[^1].TimestampUtc < since)
            {
                break;
            }
            after = TimelinePosition.Of(items[^1]);
        }

        var filedIds = database.Filing.LoadEntries(now)
            .Where(entry => entry.SentAtUtc >= since && resolver.ResolveThreadKey(entry.ContactKey) == thread)
            .Select(entry => entry.SourceId)
            .ToList();
        var filed = database.Filing.LoadGhosts(filedIds).Select(ghost => ghost.Item);

        return CallerBrief.Gather(resolver, thread, live, filed, now);
    }

    private static async Task<(string? Summary, CallerBriefOutcome Outcome)> SummariseAsync(
        string caller, IReadOnlyList<CallerMessage> week, DateTimeOffset now)
    {
        if (week.Count == 0)
        {
            return (null, CallerBriefOutcome.None);
        }

        using var budget = new CancellationTokenSource(SummaryBudget);
        try
        {
            var options = Codex.Ui.Voice.VoiceOptionsAccess.ForHead(MailAccess.Account().GetAccessToken, "Post");
            await options.RefreshAsync(budget.Token);
            var client = new CallerBriefClient(MailAccess.Shared, options, HeadCredentialHealth.Store(),
                line => HeadLog.Warn(Contract, line));
            return await client.SummariseAsync(caller, week, now, budget.Token);
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Contract, "The caller brief’s summary failed", e);
            return (null, CallerBriefOutcome.Failed);
        }
    }

    // The contact card's own photo, shrunk as Dash's photos are; none when the number has no card or the card no photo.
    private static byte[]? Photo(Context context, string phone)
    {
        try
        {
            var lookup = Android.Net.Uri.WithAppendedPath(ContactsContract.PhoneLookup.ContentFilterUri!, Android.Net.Uri.Encode(phone));
            using var cursor = context.ContentResolver!.Query(lookup!, [ContactsContract.PhoneLookup.InterfaceConsts.Id], null, null, null);
            if (cursor is null || !cursor.MoveToFirst())
            {
                return null;
            }

            var contact = ContentUris.WithAppendedId(ContactsContract.Contacts.ContentUri!, cursor.GetLong(0));
            using var stream = ContactsContract.Contacts.OpenContactPhotoInputStream(context.ContentResolver, contact, true);
            if (stream is null)
            {
                return null;
            }

            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return DashPhotos.Shrink(copy.ToArray());
        }
        catch (Java.Lang.SecurityException)
        {
            HeadLog.Denied("READ_CONTACTS");
            return null;
        }
    }

    private static void Reply(
        Context context, string requestId, string stage, byte[]? photo, IReadOnlyList<LastHourWords> lastHour, int weekCount, string? summary)
    {
        var before = ContractCourier.Before(context, CallerBriefContract.FlyleafPackage, CallerBriefContract.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return;
        }

        try
        {
            var intent = new Intent(CallerBriefContract.ReplyAction);
            intent.SetComponent(new ComponentName(CallerBriefContract.FlyleafPackage, CallerBriefContract.ReplyReceiver));
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.PutExtra(CallerBriefContract.RequestIdExtra, requestId);
            intent.PutExtra(CallerBriefContract.StageExtra, stage);
            intent.PutExtra(CallerBriefContract.WeekExtra, weekCount);
            if (photo is not null)
            {
                intent.PutExtra(CallerBriefContract.PhotoExtra, photo);
            }
            intent.PutExtra(CallerBriefContract.WordsExtra, lastHour.Select(words => words.Words).ToArray());
            intent.PutExtra(CallerBriefContract.SentAtExtra, lastHour.Select(words => words.SentAtUtc.ToUnixTimeMilliseconds()).ToArray());
            intent.PutExtra(CallerBriefContract.RoutesExtra, lastHour.Select(words => words.Route).ToArray());
            if (summary is not null)
            {
                intent.PutExtra(CallerBriefContract.SummaryExtra, summary);
            }
            context.SendBroadcast(intent, CallerBriefContract.Permission);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }
}
