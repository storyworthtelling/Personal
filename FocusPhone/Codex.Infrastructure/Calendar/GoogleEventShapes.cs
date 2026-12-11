using System.Globalization;
using Codex.Domain.Post;
using GoogleDateTime = global::Google.Apis.Calendar.v3.Data.EventDateTime;
using GoogleEvent = global::Google.Apis.Calendar.v3.Data.Event;

namespace Codex.Infrastructure.Calendar;

/// <summary>
/// Post's events into Google's and back. Pure, so each rule has a test on a plain <c>Event</c>. Events carry no reminders (the
/// owner's ruling) and nothing in them marks them as Post's: the book Post keeps is the only record of that.
/// </summary>
public static class GoogleEventShapes
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string Cancelled = "cancelled"; // not copy: the status word Google sends

    public static GoogleEvent ToGoogle(ExtractedEvent item, EventSlot slot, TimeZoneInfo zone) => new()
    {
        Summary = item.Title,
        Location = item.Location,
        Start = Edge(slot.Start, slot.StartDate, slot.AllDay, zone),
        End = Edge(slot.End, slot.EndDate, slot.AllDay, zone),
        Recurrence = item.Repeat is { } repeat ? ["RRULE:" + repeat.Rule(slot.AllDay, zone)] : null,
        Reminders = new GoogleEvent.RemindersData { UseDefault = false, Overrides = [] },
    };

    /// <summary>A patch that sets only the values given: the slot, and a location or title when they changed.</summary>
    public static GoogleEvent PatchFrom(EventSlot slot, string? location, string? title, TimeZoneInfo zone) => new()
    {
        Summary = title,
        Location = location,
        Start = Edge(slot.Start, slot.StartDate, slot.AllDay, zone),
        End = Edge(slot.End, slot.EndDate, slot.AllDay, zone),
    };

    /// <summary>A patch that puts an event back as it was.</summary>
    public static GoogleEvent PatchFrom(EventSnapshot snapshot, TimeZoneInfo zone) => new()
    {
        Summary = snapshot.Title,
        Location = snapshot.Location ?? string.Empty,
        Start = Edge(snapshot.Start, DateOnly.FromDateTime(snapshot.Start.DateTime), snapshot.AllDay, zone),
        End = Edge(snapshot.End, DateOnly.FromDateTime(snapshot.End.DateTime), snapshot.AllDay, zone),
    };

    /// <summary>The event as the planner sees it; null for one that is cancelled or has no readable start, which is nothing to compare against.</summary>
    public static ExistingEvent? FromGoogle(GoogleEvent google, string calendarId, TimeZoneInfo zone)
    {
        if (string.Equals(google.Status, Cancelled, StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(google.Id))
        {
            return null;
        }

        var title = google.Summary ?? string.Empty;
        var recurring = !string.IsNullOrEmpty(google.RecurringEventId);
        if (DateOnly.TryParseExact(google.Start?.Date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            var last = DateOnly.TryParseExact(google.End?.Date, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var exclusive) && exclusive > day ? exclusive : day.AddDays(1);
            return new ExistingEvent(google.Id, calendarId, title, day, LocalMidnight(day, zone), LocalMidnight(last, zone), true, google.Location, recurring);
        }

        if (google.Start?.DateTimeDateTimeOffset is { } start && google.End?.DateTimeDateTimeOffset is { } end)
        {
            var local = TimeZoneInfo.ConvertTime(start, zone);
            return new ExistingEvent(google.Id, calendarId, title, DateOnly.FromDateTime(local.DateTime), start, end, false, google.Location, recurring);
        }

        return null;
    }

    private static GoogleDateTime Edge(DateTimeOffset moment, DateOnly day, bool allDay, TimeZoneInfo zone) =>
        allDay
            ? new GoogleDateTime { Date = day.ToString(DateFormat, CultureInfo.InvariantCulture) }
            : new GoogleDateTime { DateTimeDateTimeOffset = moment, TimeZone = zone.Id };

    private static DateTimeOffset LocalMidnight(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }
}
