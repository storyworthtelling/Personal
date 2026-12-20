using System.Globalization;
using Foreword.Domain.Models;
using Storyworthtelling.Time;

namespace Foreword.Domain.Calendar;

/// <summary>One square of the month: its day, whether it has gone, whether it is today, and whether anything is on the calendar.</summary>
public sealed record MonthDay(int Day, bool Gone, bool IsToday, bool Busy);

/// <summary>
/// The month hanging on Today's wall calendar (Phase 2 design, the owner's approved mock-up B): a
/// Sunday-first sheet, blank squares before the first, the days gone struck through, today ringed
/// and a dot on each day with something on the calendar.
/// </summary>
public sealed record MonthSheet(string MonthName, IReadOnlyList<MonthDay?> Cells, string Description)
{
    /// <summary>The weekday letters across the top, Sunday first, as the mock-up draws them.</summary>
    public static IReadOnlyList<string> Weekdays { get; } = ["S", "M", "T", "W", "T", "F", "S"];

    public static MonthSheet For(DateOnly today, IReadOnlySet<int> busyDays)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        var cells = new List<MonthDay?>();
        for (var blank = 0; blank < (int)first.DayOfWeek; blank++)
        {
            cells.Add(null);
        }

        var length = DateTime.DaysInMonth(today.Year, today.Month);
        for (var day = 1; day <= length; day++)
        {
            cells.Add(new MonthDay(day, day < today.Day, day == today.Day, busyDays.Contains(day)));
        }

        var name = first.ToString("MMMM", CultureInfo.InvariantCulture);
        var description = $"{name}. Today is {today.DayOfWeek} the {Ordinal(today.Day)}.";
        if (busyDays.Count > 0)
        {
            description += $" {Quantities.Count(busyDays.Count, "day has", "days have")} something on the calendar.";
        }

        return new MonthSheet(name, cells, description);
    }

    private static string Ordinal(int day) =>
        day + (day % 100 is >= 11 and <= 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" });
}

/// <summary>The four seasons the calendar's picture falls back to.</summary>
public enum Season
{
    Winter,
    Spring,
    Summer,
    Autumn,
}

/// <summary>Which season a month is in (the household's, in the northern half), and its painted picture.</summary>
public static class Seasons
{
    public static Season Of(int month) => month switch
    {
        12 or 1 or 2 => Season.Winter,
        3 or 4 or 5 => Season.Spring,
        6 or 7 or 8 => Season.Summer,
        _ => Season.Autumn,
    };

    /// <summary>The picture shipped with the app for a season, as an asset path. A painted month replaces it.</summary>
    public static string Picture(Season season) => "calendar/" + season.ToString().ToLowerInvariant() + ".webp"; // not copy: an asset path
}

/// <summary>Which days of today's month have something on the calendar.</summary>
public static class BusyDays
{
    /// <summary>
    /// Every day of the month an event touches. An all-day event's end is the day after it, and a
    /// timed event that ends at midnight does not touch the next day. Foreword's own Task time
    /// blocks are not something on the calendar.
    /// </summary>
    public static IReadOnlySet<int> In(DateOnly today, IEnumerable<CalendarEvent> events)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var days = new HashSet<int>();

        foreach (var calendarEvent in events)
        {
            if (calendarEvent.TaskTimeKey is not null)
            {
                continue;
            }

            var start = DateOnly.FromDateTime(calendarEvent.Start);
            var end = DateOnly.FromDateTime(calendarEvent.End > calendarEvent.Start ? calendarEvent.End.AddTicks(-1) : calendarEvent.Start);
            if (calendarEvent.IsAllDay)
            {
                end = DateOnly.FromDateTime(calendarEvent.End).AddDays(-1);
                if (end < start) end = start;
            }

            for (var day = start < first ? first : start; day <= end && day <= last; day = day.AddDays(1))
            {
                days.Add(day.Day);
            }
        }

        return days;
    }

    /// <summary>The days as kept between visits: the month they belong to, then the days ("2026-12:3,24").</summary>
    public static string Encode(DateOnly today, IReadOnlySet<int> days) =>
        today.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ":" + string.Join(",", days.Order()); // not copy: a stored value

    /// <summary>The kept days, or none when they were for another month or will not read.</summary>
    public static IReadOnlySet<int> Decode(DateOnly today, string? kept)
    {
        var month = today.ToString("yyyy-MM", CultureInfo.InvariantCulture) + ":"; // not copy: a stored value
        if (kept is null || !kept.StartsWith(month, StringComparison.Ordinal))
        {
            return new HashSet<int>();
        }

        var days = new HashSet<int>();
        foreach (var part in kept[month.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var day) && day is >= 1 and <= 31)
            {
                days.Add(day);
            }
        }

        return days;
    }
}
