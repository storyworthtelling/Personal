using Codex.Domain.Post;

namespace Codex.Infrastructure.Calendar;

/// <summary>The calendar Post writes through. Every failure is an <see cref="EventCalendarException"/> with a fixed sentence: nothing a calendar said is quoted.</summary>
public interface IEventCalendar
{
    Task<IReadOnlyList<ExistingEvent>> EventsOnAsync(string calendarId, DateOnly day, TimeZoneInfo zone, CancellationToken cancellation);

    /// <returns>The new event's id.</returns>
    Task<string> InsertAsync(string calendarId, ExtractedEvent item, EventSlot slot, TimeZoneInfo zone, CancellationToken cancellation);

    Task UpdateAsync(string calendarId, string eventId, EventSlot slot, string? location, string? title, TimeZoneInfo zone, CancellationToken cancellation);

    Task RestoreAsync(string calendarId, string eventId, EventSnapshot before, TimeZoneInfo zone, CancellationToken cancellation);

    Task DeleteAsync(string calendarId, string eventId, CancellationToken cancellation);
}

public class EventCalendarException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>The event is not on the calendar any more (someone deleted it): an undo of it has nothing left to do.</summary>
public sealed class EventGoneException() : EventCalendarException("That event is already gone from the calendar.");

/// <summary>What the clash check needs from outside: the parents' days, and how long a drive takes. Either may know nothing.</summary>
public interface IClashSources
{
    /// <returns>One list of events per parent whose calendar could be read. Empty when none could.</returns>
    Task<IReadOnlyList<IReadOnlyList<ExistingEvent>>> ParentDaysAsync(DateOnly day, TimeZoneInfo zone, CancellationToken cancellation);

    /// <returns>Minutes by car, or null when it can't be said.</returns>
    Task<int?> DriveMinutesAsync(string from, string to, DateTimeOffset arriveBy, CancellationToken cancellation);
}

/// <summary>A message to read for occasions: where it came from, and an id that is the same every time it is read.</summary>
public sealed record IncomingMessage(string SourceId, string From, string? Subject, string? Body);

public enum EventResult
{
    Created,
    Updated,
    Unchanged,
    NeedsConfirmation,
    NoCalendar,
    Failed,
}

public sealed record EventOutcome(EventResult Result, string Title, DateOnly Day, string? CalendarId, string? ChangeId)
{
    /// <summary>Why a write failed, in the calendar adapter's own fixed sentence, which quotes nothing; null when none did.</summary>
    public string? Cause { get; init; }
}

public sealed record MailEventRun(PostChangeBook Book, IReadOnlyList<EventOutcome> Outcomes);

/// <summary>
/// Puts what a message proposes on the household's calendars, by <see cref="EventPlanner"/>'s decisions, and records each change
/// so it can be undone. It writes only to calendars <see cref="EventHousehold.RequireWritable"/> allows, asked before every write,
/// and it takes the book and gives the new one back, so the caller decides when it is saved. A message is marked read only when
/// nothing failed, so a failure is tried again on the next sync rather than lost.
///
/// <para>The log line is counts only. A title, a calendar or a person never reaches it.</para>
/// </summary>
public sealed class MailEventService(IEventCalendar calendar, Func<DateTimeOffset> clock, Action<bool, string>? trail = null, IClashSources? clashes = null)
{
    public async Task<MailEventRun> ApplyAsync(
        PostChangeBook book, IncomingMessage message, IReadOnlyList<ExtractedEvent> events, EventHousehold household, CancellationToken cancellation = default)
    {
        if (book.WasSeen(message.SourceId) || events.Count == 0)
        {
            return new MailEventRun(events.Count == 0 && !book.WasSeen(message.SourceId) ? book.MarkSeen(message.SourceId, clock()).Prune(clock()) : book, []);
        }

        var outcomes = new List<EventOutcome>();
        foreach (var item in events)
        {
            var match = ChildMatch.Find(household.Profiles, message.From, message.Subject, message.Body, item.Who);
            var targets = household.TargetsFor(match);
            if (targets.Count == 0)
            {
                outcomes.Add(new EventOutcome(EventResult.NoCalendar, item.Title, item.StartsOn, null, null));
                continue;
            }

            foreach (var calendarId in targets)
            {
                var (next, outcome) = await ApplyOneAsync(book, message, item, calendarId, household, cancellation);
                book = next;
                outcomes.Add(outcome);
            }
        }

        var now = clock();
        if (outcomes.All(outcome => outcome.Result != EventResult.Failed))
        {
            book = book.MarkSeen(message.SourceId, now);
        }

        trail?.Invoke(
            outcomes.Any(outcome => outcome.Result == EventResult.Failed),
            $"POST EVENTS read: events={events.Count} created={Count(outcomes, EventResult.Created)} updated={Count(outcomes, EventResult.Updated)} " +
            $"same={Count(outcomes, EventResult.Unchanged)} asked={Count(outcomes, EventResult.NeedsConfirmation)} nowhere={Count(outcomes, EventResult.NoCalendar)} failed={Count(outcomes, EventResult.Failed)} asks={events.Sum(item => item.Asks.Count)}{Causes(outcomes)}");
        return new MailEventRun(book.Prune(now), outcomes);
    }

    /// <summary>
    /// The owner said an asked-about event is right: it is decided again as if the reading had been sure, so a create is a create and a change
    /// to an existing event is an update, and the ask is closed. When the write fails the ask stays, so it can be tried again.
    /// </summary>
    public async Task<MailEventRun> ConfirmAsync(PostChangeBook book, string pendingId, EventHousehold household, CancellationToken cancellation = default)
    {
        var ask = book.Pending.FirstOrDefault(item => item.Id == pendingId);
        if (ask is null)
        {
            return new MailEventRun(book, []);
        }

        var message = new IncomingMessage(ask.SourceId, string.Empty, null, null);
        var (next, outcome) = await ApplyOneAsync(book, message, ask.Event with { Confidence = EventConfidence.High }, ask.CalendarId, household, cancellation, owned: true);
        if (outcome.Result is EventResult.Failed or EventResult.NeedsConfirmation)
        {
            return new MailEventRun(book, [outcome]);
        }

        trail?.Invoke(false, "POST EVENTS confirmed: done");
        return new MailEventRun(next.Resolve(pendingId), [outcome]);
    }

    /// <summary>The owner said an asked-about event is not right: the ask is closed and nothing is written.</summary>
    public PostChangeBook Dismiss(PostChangeBook book, string pendingId) => book.Resolve(pendingId);

    /// <summary>Puts back what a change did: deletes what was created, restores what was changed. An event someone already deleted is a finished undo.</summary>
    public async Task<PostChangeBook> UndoAsync(PostChangeBook book, string changeId, EventHousehold household, CancellationToken cancellation = default)
    {
        var plan = book.PlanUndo(changeId);
        if (plan is null)
        {
            return book;
        }

        try
        {
            switch (plan)
            {
                case UndoPlan.Delete delete:
                    household.RequireWritable(delete.CalendarId);
                    await calendar.DeleteAsync(delete.CalendarId, delete.EventId, cancellation);
                    break;
                case UndoPlan.Restore restore:
                    household.RequireWritable(restore.CalendarId);
                    await calendar.RestoreAsync(restore.CalendarId, restore.EventId, restore.Before, household.Zone, cancellation);
                    break;
            }
        }
        catch (EventGoneException)
        {
            // Nothing left to take back.
        }

        trail?.Invoke(false, "POST EVENTS undo: done");
        return book.MarkUndone(changeId);
    }

    private async Task<(PostChangeBook Book, EventOutcome Outcome)> ApplyOneAsync(
        PostChangeBook book, IncomingMessage message, ExtractedEvent item, string calendarId, EventHousehold household, CancellationToken cancellation, bool owned = false)
    {
        try
        {
            household.RequireWritable(calendarId);
            var slot = EventSlot.Resolve(item, household.Zone);
            var onTheDay = await calendar.EventsOnAsync(calendarId, item.StartsOn, household.Zone, cancellation);
            var now = clock();

            var decision = EventPlanner.Decide(item, slot, onTheDay);
            if (!owned && decision is EventDecision.Create or EventDecision.Update
                && await ClashAsync(slot, item.Location, onTheDay, (decision as EventDecision.Update)?.Existing.Id, household.Zone, cancellation) is { } clash)
            {
                var held = new PendingEvent(NewId(), message.SourceId, now, calendarId, (decision as EventDecision.Update)?.Existing.Id, ConfirmReason.Clash, item, clash);
                return (book.AddPending(held), new EventOutcome(EventResult.NeedsConfirmation, item.Title, item.StartsOn, calendarId, null));
            }

            switch (decision)
            {
                case EventDecision.Create create:
                    household.RequireWritable(calendarId);
                    var id = await calendar.InsertAsync(calendarId, create.Event, create.Slot, household.Zone, cancellation);
                    var created = NewId();
                    var after = new EventSnapshot(item.Title, slot.AllDay, slot.Start, slot.End, item.Location, item.Repeat?.Rule(slot.AllDay, household.Zone));
                    return (PostAsks.Note(book, message.SourceId, calendarId, id, item).Record(new ChangeEntry(created, now, ChangeKind.Created, calendarId, id, message.SourceId, null, after, false)),
                        new EventOutcome(EventResult.Created, item.Title, item.StartsOn, calendarId, created));

                case EventDecision.Update update:
                    household.RequireWritable(calendarId);
                    await calendar.UpdateAsync(calendarId, update.Existing.Id, update.Slot, update.Location, update.Title, household.Zone, cancellation);
                    var changed = NewId();
                    var before = new EventSnapshot(update.Existing.Title, update.Existing.AllDay, update.Existing.Start, update.Existing.End, update.Existing.Location, null);
                    var result = new EventSnapshot(update.Title ?? update.Existing.Title, update.Slot.AllDay, update.Slot.Start, update.Slot.End, update.Location ?? update.Existing.Location, null);
                    return (PostAsks.Note(book, message.SourceId, calendarId, update.Existing.Id, item).Record(new ChangeEntry(changed, now, ChangeKind.Updated, calendarId, update.Existing.Id, message.SourceId, before, result, false)),
                        new EventOutcome(EventResult.Updated, item.Title, item.StartsOn, calendarId, changed));

                case EventDecision.Confirm confirm:
                    var ask = new PendingEvent(NewId(), message.SourceId, now, calendarId, confirm.Existing?.Id, confirm.Reason, item);
                    return (book.AddPending(ask), new EventOutcome(EventResult.NeedsConfirmation, item.Title, item.StartsOn, calendarId, null));

                case EventDecision.NoChange same:
                    return (PostAsks.Note(book, message.SourceId, calendarId, same.Existing.Id, item), new EventOutcome(EventResult.Unchanged, item.Title, item.StartsOn, calendarId, null));

                default:
                    return (book, new EventOutcome(EventResult.Unchanged, item.Title, item.StartsOn, calendarId, null));
            }
        }
        catch (EventCalendarException failure)
        {
            return (book, new EventOutcome(EventResult.Failed, item.Title, item.StartsOn, calendarId, null) { Cause = failure.Message });
        }
    }

    // Nothing is known to clash when nothing could be asked: an unread parent calendar or an unknown drive is not "busy".
    private async Task<EventClash?> ClashAsync(
        EventSlot slot, string? location, IReadOnlyList<ExistingEvent> onTheDay, string? ignoring, TimeZoneInfo zone, CancellationToken cancellation)
    {
        var others = onTheDay.Where(item => item.Id != ignoring).ToList();
        IReadOnlyList<IReadOnlyList<ExistingEvent>> parents = [];
        var drives = new Dictionary<(string, string), int>();
        if (clashes is not null && !slot.AllDay)
        {
            try
            {
                parents = await clashes.ParentDaysAsync(DateOnly.FromDateTime(slot.Start.DateTime), zone, cancellation);
                foreach (var (from, to) in ConflictCheck.DrivesNeeded(slot, location, others))
                {
                    var arriveBy = slot.Start;
                    if (await clashes.DriveMinutesAsync(from, to, arriveBy, cancellation) is { } minutes)
                    {
                        drives[(from, to)] = minutes;
                    }
                }
            }
            catch (EventCalendarException)
            {
                // What could not be read is simply not counted.
            }
        }

        return ConflictCheck.Find(slot, location, others, parents, drives);
    }

    private static int Count(IReadOnlyList<EventOutcome> outcomes, EventResult result) => outcomes.Count(outcome => outcome.Result == result);

    private static string Causes(IReadOnlyList<EventOutcome> outcomes)
    {
        var causes = outcomes.Where(outcome => outcome.Cause is not null).GroupBy(outcome => outcome.Cause!, StringComparer.Ordinal)
            .Select(group => $"{group.Count()}x {group.Key}").ToList();
        return causes.Count == 0 ? string.Empty : " because " + string.Join(" ", causes);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");
}
