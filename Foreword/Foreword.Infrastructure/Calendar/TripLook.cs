using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;

namespace Foreword.Infrastructure.Calendar;

/// <summary>
/// One look at the calendar for this phone's person's trips. Only calendars the owner has placed count, and only events in
/// their own column, so somebody else's trip on a shared calendar is not theirs. When a calendar would not open, what the
/// last look found is kept beside what this one did, since a trip that can't be seen has not been called off.
/// </summary>
public sealed class TripLook(IGoogleCalendarClient calendar, CalendarColumnMapper mapper)
{
    /// <summary>How far ahead a trip is looked for.</summary>
    public const int DaysAhead = 45;

    public async Task<AwayPause> LookAsync(AwayPause away, DateOnly today)
    {
        var read = await calendar.GetEventsInRange(today, today.AddDays(DaysAhead));
        var placed = HeldCalendars.Split([.. read.Events.Where(e => !mapper.IsNotPrinted(e.SourceCalendarId))], mapper.KnownCalendars()).Printed;
        var found = TripFinder.Find(mapper.Assign(placed).Where(e => e.Columns.Contains(mapper.Owner)), today);

        if (read.Unreadable.Count > 0)
        {
            found = [.. found.Concat(away.Trips.Where(trip => trip.Until >= today)).DistinctBy(trip => trip.Key).OrderBy(trip => trip.From)];
        }

        return away.WithFound(found);
    }
}
