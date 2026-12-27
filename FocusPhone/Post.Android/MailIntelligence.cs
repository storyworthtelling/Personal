using Android.Content;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Email;
using Codex.Infrastructure.Storage;
using Codex.Ui.Voice;

namespace Post;

/// <summary>
/// The pass that sorts mail, ages out trivia, and hands balances to Index. It runs inside
/// the sync rather than on its own schedule (T29) — the messages are already in hand, the
/// phone is already awake, and a second worker would be a second thing to go wrong.
///
/// The order is deliberate: rules first, the model only for what the rules could not
/// place, and the owner's corrections over everything. That keeps most of the owner's
/// correspondence off the network entirely and makes an absent key a degradation rather
/// than a failure.
///
/// Nothing here may throw. It runs after mail has arrived and before nothing at all — a
/// classification that fails should leave the message unsorted, never leave the sync
/// broken.
/// </summary>
internal static class MailIntelligence
{
    // One pass at a time in the process: the worker, the Mailbox opening and an act's own sync can each start one, and two
    // together read the same unjudged message, ask Claude twice and each put its event on the calendar. The mail is read
    // only once a pass has its turn, so the second finds it judged.
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    public static async Task RunAsync(
        Context context, TimelineDatabase database, MailReadingClient? reader, DateTimeOffset now, FlyerReadingClient? flyers = null)
    {
        await OneAtATime.WaitAsync();
        try
        {
            await SortAsync(context, database, reader, now, flyers);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private static async Task SortAsync(
        Context context, TimelineDatabase database, MailReadingClient? reader, DateTimeOffset now, FlyerReadingClient? flyers)
    {
        var promotions = SenderPromotionStore.Load(context);
        database.Judgements.ForgetBefore(now - MailJudgementStore.Keep);
        var asked = 0;
        var placed = 0;
        var remembered = 0;
        var stoppedAfterFailure = false;
        // The household's calendars, opened once a pass and only when there is a reader to find events: null means the
        // dates are offered on the correspondence as before.
        var events = reader is null ? null : await PostEvents.OpenAsync(context);

        foreach (var item in database.Cache.LoadRecent(limit: 300))
        {
            if (item.Kind != TimelineItemKind.Email || item.MailClass is not null)
            {
                continue; // already judged, or not mail
            }

            try
            {
                // Judged before and re-fetched since (aged-out mail is still at the source, and
                // every reconcile reads thirty days back): the old verdict, with the owner's
                // corrections over it, and no second call, date offer or balance hand-off.
                if (database.Judgements.Find(item.SourceId) is { } known)
                {
                    var signals = new MailSignals(item.FromAddress ?? item.ContactKey, item.Subject, HasListUnsubscribe: false);
                    database.Cache.Upsert([item with { MailClass = promotions.Apply(signals, known) ?? known }]);
                    remembered++;
                    continue;
                }

                // After a failed call the rest of the pass is rules only: a refused key, a rate limit or an empty
                // balance would refuse every message the same way, and each refusal is a request (audit 11 §10).
                var (reading, byClaude) = await ReadAsync(item, promotions, stoppedAfterFailure ? null : reader, events?.ZoneName);
                if (byClaude)
                {
                    asked++;
                    placed += reading.Kind is null ? 0 : 1;
                    stoppedAfterFailure = reading.CallFailed;
                }
                var placedEvents = byClaude && events is not null && reading.Kind is not MailClass.Marketing && reading.Events.Count > 0
                    ? await events.ApplyAsync(item, reading)
                    : EventsPlaced.No;
                if (placedEvents == EventsPlaced.Failed)
                {
                    if (EventRetryStore.AskAgain(context, item.SourceId))
                    {
                        continue; // left unjudged, so the next sync reads it and tries the calendar again
                    }

                    placedEvents = EventsPlaced.No;
                }
                else if (placedEvents != EventsPlaced.No)
                {
                    EventRetryStore.Landed(context, item.SourceId);
                }

                if (placedEvents == EventsPlaced.No)
                {
                    OfferAnyDetectedDate(context, item, reading.Event, now);
                }

                if (placedEvents == EventsPlaced.Settled && item.Kind == TimelineItemKind.Email)
                {
                    // Handled: the email is filed (a ghost kept, the source delete owed), not deleted. Its verdict is
                    // remembered, but it is not put back in the cache.
                    Filing.File(context, item, now);
                    if (reading.Kind is not null)
                    {
                        database.Judgements.Remember(item.SourceId, reading.Kind.Value, now);
                    }

                    continue;
                }

                if (reading.Kind is null)
                {
                    continue; // genuinely no idea; it waits, like anything unjudged
                }

                database.Judgements.Remember(item.SourceId, reading.Kind.Value, now);
                database.Cache.Upsert([item with { MailClass = reading.Kind }]);
            }
            catch (Exception e)
            {
                Android.Util.Log.Warn("Post", $"Could not judge {item.SourceId}: {e}");
                PostDiagnostics.LogWarning("Mail", $"Could not judge {item.SourceId}", e);
            }
        }

        // One line a sync, and only when Claude was asked: how many it placed is the measure of
        // whether the model half is working. Asked many and placed none is a key or reply problem,
        // since the reader returns "no idea" for every failure rather than throwing.
        if (asked > 0)
        {
            PostDiagnostics.LogInfo("Mail", $"MAIL SORTING asked Claude about {asked}, it placed {placed}; {remembered} re-fetched judged from memory"
                + (stoppedAfterFailure ? "; stopped asking after a failed call" : string.Empty));
        }

        TrashJunk(context, database, now);
        OfferNewsletters(context, database, now);
        OfferStatements(context, database, now);
        await AskUnsubscribesAsync(context, now);
        await FlyerIntake.RunAsync(context, flyers, events, now);
        PostAddedCourier.Send(context, now);
        PostAsksCourier.Send(context);

        AgeOutTrivia(database, now);
        if (FieldNotesStore.FirstTimeToday(context, DateOnly.FromDateTime(now.LocalDateTime)))
        {
            NoteWhatTheDeferredWorkNeeds(context, database);
        }
    }

    // Returns the whole reading, not just the kind. The first version of this took the kind
    // and dropped the event on the floor — the detection ran, cost a token, and produced
    // nothing anywhere, so there was no way to tell whether it worked.
    private static async Task<(MailReading Reading, bool ByClaude)> ReadAsync(
        TimelineItem item, SenderPromotions promotions, MailReadingClient? reader, string? zoneName)
    {
        var from = item.FromAddress ?? item.ContactKey;
        var signals = new MailSignals(from, item.Subject, HasListUnsubscribe: false);

        // The owner's own word comes first: a sender they marked as marketing (or promoted) is
        // never sent to Claude again.
        if (promotions.Corrected(signals) is { } corrected)
        {
            return (new MailReading(corrected, Event: null), false);
        }

        var verdict = MailRules.Classify(signals);
        if (verdict.Kind is { } byRule)
        {
            return (new MailReading(promotions.Apply(signals, byRule), Event: null), false);
        }

        // The rules place most machine mail and every bill. What is left is either a real
        // message or a list of unknown kind, and only reading it can say which.
        if (reader is null)
        {
            return (new MailReading(
                promotions.Apply(signals, verdict.KnownMachine ? MailClass.Marketing : null), Event: null), false);
        }

        var reading = await reader.ReadAsync(
            from, item.Subject, item.Body, sentOn: DateOnly.FromDateTime(item.TimestampUtc.LocalDateTime), zoneName: zoneName);
        return (reading with { Kind = promotions.Apply(signals, reading.Kind) }, true);
    }

    // A detected date goes two places: onto the correspondence as a proposal the owner can
    // accept, and into the field notes so the detection itself can be judged. Detection that
    // is never accepted is detection that is wrong, and only the second number says so.
    //
    // The day is read here rather than at the fold because this is where the phone is
    // already awake. A calendar that cannot be read is recorded as UNCHECKED, never as
    // clear — the proposal then says so rather than implying the day is free.
    private static void OfferAnyDetectedDate(
        Context context, TimelineItem item, ProposedEvent? detected, DateTimeOffset now)
    {
        if (detected is null)
        {
            return;
        }

        var day = ReadDay(context, detected.StartsOn);
        var offer = ProposedDate.From(detected, day);

        ProposedDates.Offer(context, item, detected, offer.Clashed);
        FieldNotesStore.Record(context, notes =>
            notes.WithDetectedEvent(detected.Title, detected.StartsOn, offer.Clashed, now));
    }

    // Null means nobody looked. The permission is asked for on the way in, but a sync can
    // run before the owner has answered and a policy pass can take it away afterwards, so
    // the refusal is handled rather than assumed away.
    private static IReadOnlyList<Appointment>? ReadDay(Context context, DateOnly day)
    {
        try
        {
            return CalendarAccess.Day(context, day);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Calendar", "Could not read the day for a proposed date", e);
            return null;
        }
    }

    // Bills and statements are Index's business (Phase 2, release 1): each one with money in it is offered on every
    // sync until Index places it on an account, and then it files itself. The account the owner linked this contact
    // to, if any, is the name Index is given; otherwise the contact's own name.
    private static void OfferStatements(Context context, TimelineDatabase database, DateTimeOffset now)
    {
        var offered = 0;
        var held = 0;
        StatementLinks? links = null;
        foreach (var item in database.Cache.LoadRecent(limit: 300))
        {
            if (item.Kind != TimelineItemKind.Email || item.MailClass is not { } kind)
            {
                continue;
            }

            links ??= StatementLinkStore.Load(context);
            var senderName = links.AccountFor(item.ContactKey) ?? ResolveSenderName(context, item.ContactKey);
            if (IndexHandoff.StatementFor(kind, MoneyMail.Read(item.Subject, item.Body), senderName) is not { } statement)
            {
                continue;
            }

            if (IndexCourier.Offer(context, item, statement, now))
            {
                offered++;
            }
            else
            {
                held++;
            }
        }

        if (offered + held > 0)
        {
            PostDiagnostics.LogInfo("Mail", $"MAIL STATEMENTS {offered} offered to Index, {held} not sent"); // not copy: a log line
        }
    }

    // The unsubscribes the owner asked for, once their undo window has closed (Phase 2, release 1). A one-click
    // address takes a POST with nothing more (RFC 8058); a mail address takes a message. A refusal is asked again on
    // the next sync, and a week of them is let go and said in the Mailbox. Counts only in the log: the addresses
    // carry who the owner hears from.
    private static async Task AskUnsubscribesAsync(Context context, DateTimeOffset now)
    {
        var book = UnsubscribeBook.Load(context);
        var due = book.Due(now);
        var landed = 0;
        var refused = 0;
        foreach (var owed in due)
        {
            var ok = UnsubscribeRoute.Parse(owed.Route) is { } route && await AskAsync(context, route);
            UnsubscribeBook.Change(context, current => current.Record(owed.Sender, ok, now));
            if (ok)
            {
                landed++;
            }
            else
            {
                refused++;
            }
        }

        var letGo = 0;
        UnsubscribeBook.Change(context, current => letGo = current.LetGo(now));
        if (due.Count + letGo > 0)
        {
            var line = $"MAIL UNSUBSCRIBE {landed} landed, {refused} refused, {letGo} let go"; // not copy: a log line
            if (refused + letGo > 0)
            {
                PostDiagnostics.LogWarning("Mail", line);
            }
            else
            {
                PostDiagnostics.LogInfo("Mail", line);
            }
        }
    }

    private static async Task<bool> AskAsync(Context context, UnsubscribeRoute route)
    {
        try
        {
            if (route.Kind == UnsubscribeKind.OneClick)
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, route.Stored)
                {
                    Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("List-Unsubscribe", "One-Click")]),
                };
                using var response = await Codex.Ui.Http.HeadHttp.WithTimeout(UnsubscribeTimeout).SendAsync(request);
                return response.IsSuccessStatusCode;
            }

            var account = new AccountStore(context);
            switch (MailRoute.Choose(VoiceGoogleAccount.IsSignedIn, account.IsConfigured))
            {
                case MailTransport.GmailApi:
                    await MailAccess.Api(context, account).SendAsync(route.Address!, route.Subject!, string.Empty);
                    return true;
                case MailTransport.AppPassword:
                    await new GmailClient(account.GmailAddress!, account.GmailAppPassword!)
                        .SendAsync(route.Address!, route.Subject!, string.Empty);
                    return true;
                default:
                    return false;
            }
        }
        catch (Exception e)
        {
            // The type only: a message can carry the address.
            PostDiagnostics.LogInfo("Mail", $"MAIL UNSUBSCRIBE a request failed ({e.GetType().Name})"); // not copy: a log line
            return false;
        }
    }

    private static readonly TimeSpan UnsubscribeTimeout = TimeSpan.FromSeconds(30);

    // ContactNameResolver already handles the not-in-contacts case gracefully (falls back to
    // the raw key — the email address itself for the common bill/statement sender), but a
    // ContentResolver call can still throw for reasons that have nothing to do with this
    // balance handoff (e.g. no ContentResolver on a torn-down context). A lookup failure here
    // must not break the handoff, so it degrades to no sender name rather than propagating.
    private static string? ResolveSenderName(Context context, string contactKey)
    {
        try
        {
            return ContactNameResolver.DisplayName(context, contactKey);
        }
        catch (Exception e)
        {
            Android.Util.Log.Info("Post", $"Could not resolve sender name for Index handoff: {e.Message}");
            return null;
        }
    }

    // The observations the deferred work cannot be designed without, taken once a day
    // rather than per message or per sync: how large the ghost archive actually grows (is plaintext
    // JSON to Drive on every change sane at this volume?), what the attachments look like,
    // and how many contacts have no photo (which IS the Rolodex pass's justification).
    private static void NoteWhatTheDeferredWorkNeeds(Context context, TimelineDatabase database)
    {
        try
        {
            // Measured by SQLite: the stored JSON is a fair size for the Drive backup, and no ghost is loaded.
            var archive = database.Filing.MeasureArchive();
            FieldNotesStore.Record(context, notes => notes.WithArchive(archive.Count, archive.Bytes));

            foreach (var item in database.Cache.LoadRecent(limit: 100))
            {
                if (item.Attachments.Count > 0)
                {
                    var attachments = item.Attachments
                        .Select(attachment => (attachment.MimeType, attachment.SizeBytes))
                        .ToList();
                    FieldNotesStore.Record(context, notes =>
                        notes.WithMail(hasTextPart: true, hasHtmlPart: false, attachments));
                }
            }

            var (total, withoutPhoto) = ContactPicker.PhotoCoverage(context);
            FieldNotesStore.Record(context, notes => notes.WithContacts(total, withoutPhoto));
        }
        catch (Exception e)
        {
            // Observations are never worth a failure.
            PostDiagnostics.LogWarning("FieldNotes", "Could not take the periodic observations", e);
        }
    }

    // Junk no longer stays in the Mailbox (Phase 2, release 1): everything judged marketing,
    // this pass or an earlier one whose trash failed, goes to the source's trash (Gmail keeps
    // it 30 days) and out of the cache. A failure is retried next pass; one that has gone on a
    // day is a dog-ear (JunkTrashStore, MailboxArea). One line a pass, counts only.
    private static void TrashJunk(Context context, TimelineDatabase database, DateTimeOffset now)
    {
        var trashed = 0;
        var failed = 0;
        foreach (var item in database.Cache.LoadRecent(limit: 300))
        {
            if (item.Kind != TimelineItemKind.Email || !JunkMail.IsJunk(item.MailClass))
            {
                continue;
            }

            try
            {
                SourceDeletes.DeleteEmailNow(context, item);
                trashed++;
            }
            catch (Exception e)
            {
                failed++;
                PostDiagnostics.LogWarning("Mail", "Junk mail could not be trashed at the source", e);
            }
        }

        JunkTrashStore.Record(context, failed, now);
        if (trashed + failed > 0)
        {
            var line = $"MAIL JUNK {trashed} trashed, {failed} refused"; // not copy: a log line
            if (failed > 0)
            {
                PostDiagnostics.LogWarning("Mail", line);
            }
            else
            {
                PostDiagnostics.LogInfo("Mail", line);
            }
        }
    }

    // Newsletters go to the next morning's brief and file themselves (Phase 2, release 1): each newsletter still in the
    // cache is offered to Foreword, and filed when Foreword answers that it kept it (NewsletterCourier). One still here
    // was not kept yet, so it is offered again; Foreword keeps each once by its id. One line a pass, counts only.
    private static void OfferNewsletters(Context context, TimelineDatabase database, DateTimeOffset now)
    {
        var offered = 0;
        var held = 0;
        foreach (var item in database.Cache.LoadRecent(limit: 300))
        {
            if (item.Kind != TimelineItemKind.Email || item.MailClass != MailClass.Newsletter)
            {
                continue;
            }

            if (NewsletterCourier.Offer(context, item, ResolveSenderName(context, item.ContactKey), now))
            {
                offered++;
            }
            else
            {
                held++;
            }
        }

        if (offered + held > 0)
        {
            PostDiagnostics.LogInfo("Mail", $"MAIL NEWSLETTERS {offered} offered to Foreword, {held} not sent"); // not copy: a log line
        }
    }

    // Aged-out trivia is GONE, not filed. Filing is for things the owner dealt with, and a
    // marketing email nobody opened was never dealt with — putting it in the archive would
    // make Filed a landfill instead of a record.
    private static void AgeOutTrivia(TimelineDatabase database, DateTimeOffset now)
    {
        foreach (var item in database.Cache.LoadClassified(limit: 500))
        {
            if (MailAgeing.HasExpired(item.MailClass, item.TimestampUtc, now))
            {
                database.Cache.Delete(item.Kind, item.SourceId);
            }
        }
    }
}
