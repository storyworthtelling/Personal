using System.Text.RegularExpressions;
using Foreword.Domain.Models;

namespace Foreword.Domain.Tasks;

/// <summary>
/// Trips on a calendar (the owner's ruling): an all-day event of more than one day that reads as travel, and hotel
/// bookings. Pure, over events already in the person's own column. It leans toward missing one, since a trip it
/// invents keeps tasks off the page: a school or office closure is not a trip, whatever it is called.
/// </summary>
public static partial class TripFinder
{
    // not copy: words looked for in calendar titles
    [GeneratedRegex(@"\b(trip|travel|travell?ing|vacation|vacay|holiday|getaway|cruise|camping|honeymoon|conference|convention|offsite|off-site)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Travel();

    [GeneratedRegex(@"\b(hotel|motel|inn|resort|lodge|suites|hostel|airbnb|stay at|reservation at)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Booking();

    [GeneratedRegex(@"\b(school|preschool|class|field trip|office|bank|federal|public holiday|closed|closure|observed)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NotATrip();

    public static IReadOnlyList<AwayTrip> Find(IEnumerable<CalendarEvent> events, DateOnly today)
    {
        var trips = new List<AwayTrip>();
        foreach (var e in events)
        {
            var from = DateOnly.FromDateTime(e.Start);
            var until = LastDay(e);
            if (until <= from || until < today)
            {
                continue;
            }

            if (Booking().IsMatch(e.Title))
            {
                trips.Add(AwayTrip.Of(e.Title, from, until, isBooking: true));
            }
            else if (e.IsAllDay && Travel().IsMatch(e.Title) && !NotATrip().IsMatch(e.Title))
            {
                trips.Add(AwayTrip.Of(e.Title, from, until, isBooking: false));
            }
        }

        // The same trip on two calendars is one, and a hotel inside a trip is part of it.
        var distinct = trips.DistinctBy(trip => trip.Key).ToList();
        return
        [
            .. distinct
                .Where(trip => !trip.IsBooking || !distinct.Any(whole => !whole.IsBooking && whole.From <= trip.From && whole.Until >= trip.Until))
                .OrderBy(trip => trip.From)
                .ThenBy(trip => trip.Title, StringComparer.Ordinal),
        ];
    }

    /// <summary>An all-day event ends at the midnight after its last day; anything else ends on the day it says.</summary>
    private static DateOnly LastDay(CalendarEvent e)
    {
        var end = DateOnly.FromDateTime(e.End);
        return e.IsAllDay ? end.AddDays(-1) : end;
    }
}
