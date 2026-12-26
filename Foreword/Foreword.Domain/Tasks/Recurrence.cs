using System.Globalization;
using Storyworthtelling.Time;

namespace Foreword.Domain.Tasks;

/// <summary>One of a month's three choices on the editor, in words, and what it stores.</summary>
public readonly record struct MonthChoice(MonthlyBy By, string Words);

/// <summary>
/// When a repeating task comes round (Release 2, the owner's approved mock-up): every so many days, weeks,
/// months or years, on several weekdays, by a month's date, weekday or last day, or a while after it was last
/// done. Pure and asked one day at a time, like the placement it serves.
/// </summary>
public static class Recurrence
{
    /// <summary>How far ahead <see cref="Next"/> looks before deciding a rule doesn't come round.</summary>
    private const int Horizon = 366 * 4;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] Ordinals = ["first", "second", "third", "fourth"];

    /// <summary>The days a weekly rule fires: its days, else the one day an older rule kept, else the day it started.</summary>
    public static IReadOnlyList<DayOfWeek> WeekDays(ForewordTask task) =>
        task.Days.Count > 0 ? [.. task.Days.Distinct().OrderBy(day => day)]
        : task.On is { } on ? [on]
        : task.Starts is { } starts ? [starts.DayOfWeek]
        : [];

    /// <summary>Whether a rule prints on <paramref name="day"/>: in season, and the rule comes round.</summary>
    public static bool Prints(ForewordTask task, DateOnly day) =>
        task.Season.Includes(day) && (task.FromDone ? NextAfterDone(task) is not { } due || day >= due : Falls(task, day));

    /// <summary>
    /// The day a rule counted from its last tick is next due: its last tick, else the day it started, plus the
    /// interval. Null when it has neither, so it is due now.
    /// </summary>
    public static DateOnly? NextAfterDone(ForewordTask task) =>
        (task.DoneOn ?? task.Starts) is { } from ? Add(from, task.Repeat, Math.Max(1, task.Every)) : null;

    /// <summary>The next <paramref name="count"/> days it prints, from <paramref name="from"/> on.</summary>
    public static IReadOnlyList<DateOnly> Next(ForewordTask task, DateOnly from, int count)
    {
        if (task.FromDone)
        {
            var due = NextAfterDone(task) ?? from;
            return [due < from ? from : due];
        }

        var found = new List<DateOnly>();
        for (var day = from; found.Count < count && day.DayNumber - from.DayNumber < Horizon; day = day.AddDays(1))
        {
            if (Prints(task, day))
            {
                found.Add(day);
            }
        }

        return found;
    }

    private static bool Falls(ForewordTask task, DateOnly day)
    {
        var every = Math.Max(1, task.Every);
        var starts = task.Starts;

        if (starts is { } start && day < start)
        {
            return false;
        }

        switch (task.Repeat)
        {
            case Repeat.Daily:
                return starts is not { } a || every == 1 || (day.DayNumber - a.DayNumber) % every == 0;

            case Repeat.Weekly:
                if (!WeekDays(task).Contains(day.DayOfWeek))
                {
                    return false;
                }

                if (starts is not { } w || every == 1)
                {
                    return true;
                }

                var weeks = (WeekStart(day).DayNumber - WeekStart(w).DayNumber) / 7;
                return weeks >= 0 && weeks % every == 0;

            case Repeat.Monthly:
                if (starts is not { } m)
                {
                    return false;
                }

                var months = (day.Year * 12 + day.Month) - (m.Year * 12 + m.Month);
                return months >= 0 && months % every == 0 && OnTheDay(task.MonthlyBy, m, day);

            default:
                if (starts is not { } y || day.Month != y.Month)
                {
                    return false;
                }

                var years = day.Year - y.Year;
                return years >= 0 && years % every == 0 && OnTheDay(task.MonthlyBy, y, day);
        }
    }

    /// <summary>Whether <paramref name="day"/> is the month's day, counted as the start was.</summary>
    private static bool OnTheDay(MonthlyBy by, DateOnly start, DateOnly day)
    {
        var length = DateTime.DaysInMonth(day.Year, day.Month);
        return by switch
        {
            MonthlyBy.LastDay => day.Day == length,
            MonthlyBy.Weekday => day.DayOfWeek == start.DayOfWeek && (IsLast(start)
                ? day.Day + 7 > length
                : (day.Day - 1) / 7 == (start.Day - 1) / 7),
            _ => day.Day == Math.Min(start.Day, length),
        };
    }

    /// <summary>Whether a day is its weekday's last in the month: the reading "the last Friday" takes.</summary>
    private static bool IsLast(DateOnly day) => day.Day + 7 > DateTime.DaysInMonth(day.Year, day.Month);

    private static DateOnly WeekStart(DateOnly day) => day.AddDays(-(int)day.DayOfWeek);

    private static DateOnly Add(DateOnly from, Repeat unit, int count) => unit switch
    {
        Repeat.Daily => from.AddDays(count),
        Repeat.Weekly => from.AddDays(7 * count),
        Repeat.Monthly => from.AddMonths(count),
        _ => from.AddYears(count),
    };

    // ---- words ----

    /// <summary>The rule said out loud, as the post-it and the editor print it.</summary>
    public static string Words(ForewordTask task)
    {
        var every = Math.Max(1, task.Every);

        if (task.FromDone)
        {
            return Interval(task) + " after it’s done";
        }

        switch (task.Repeat)
        {
            case Repeat.Daily:
                return every == 1 ? "Every day" : $"Every {every} days";

            case Repeat.Weekly:
                var days = Join(WeekDays(task).OrderBy(day => ((int)day + 6) % 7).Select(day => day.ToString()));
                if (days.Length == 0)
                {
                    return every == 1 ? "Every week" : $"Every {every} weeks";
                }

                return every switch
                {
                    1 => "Every " + days,
                    2 => "Every other " + days,
                    _ => $"Every {every} weeks on {days}",
                };

            case Repeat.Monthly:
                var of = every switch { 1 => "every month", 2 => "every other month", _ => $"every {every} months" };
                return task.Starts is { } m ? $"{MonthDay(task.MonthlyBy, m)} of {of}" : "Every month";

            default:
                var year = every switch { 1 => "Every year", 2 => "Every other year", _ => $"Every {every} years" };
                return task.Starts is { } y ? $"{year} on {YearDay(task.MonthlyBy, y)}" : year;
        }
    }

    /// <summary>How far apart: "2 weeks", "1 month". The editor's Every row.</summary>
    public static string Interval(ForewordTask task)
    {
        var every = Math.Max(1, task.Every);
        return task.Repeat switch
        {
            Repeat.Daily => Quantities.Count(every, "day", "days"),
            Repeat.Weekly => Quantities.Count(every, "week", "weeks"),
            Repeat.Monthly => Quantities.Count(every, "month", "months"),
            _ => Quantities.Count(every, "year", "years"),
        };
    }

    /// <summary>A month's (or a year's) three choices, worked out from the day the rule started.</summary>
    public static IReadOnlyList<MonthChoice> MonthChoices(DateOnly start, Repeat unit)
    {
        var bys = new[] { MonthlyBy.Date, MonthlyBy.Weekday, MonthlyBy.LastDay };
        return [.. bys.Select(by => new MonthChoice(by, unit == Repeat.Yearly ? Capital(YearDay(by, start)) : MonthDay(by, start)))];
    }

    /// <summary>"The 26th", "The last Friday", "The last day".</summary>
    private static string MonthDay(MonthlyBy by, DateOnly start) => by switch
    {
        MonthlyBy.LastDay => "The last day",
        MonthlyBy.Weekday => $"The {Ordinal(start)} {start.DayOfWeek}",
        _ => "The " + Nth(start.Day),
    };

    /// <summary>"14 March", "the second Saturday of March", "the last day of March".</summary>
    private static string YearDay(MonthlyBy by, DateOnly start)
    {
        var month = start.ToString("MMMM", Invariant);
        return by switch
        {
            MonthlyBy.LastDay => $"the last day of {month}",
            MonthlyBy.Weekday => $"the {Ordinal(start)} {start.DayOfWeek} of {month}",
            _ => $"{start.Day} {month}",
        };
    }

    private static string Ordinal(DateOnly day) => IsLast(day) ? "last" : Ordinals[(day.Day - 1) / 7];

    private static string Nth(int day) => day + (day is 11 or 12 or 13 ? "th" : (day % 10) switch
    {
        1 => "st",
        2 => "nd",
        3 => "rd",
        _ => "th",
    });

    private static string Capital(string words) => words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];

    private static string Join(IEnumerable<string> parts)
    {
        var list = parts.ToList();
        return list.Count switch
        {
            0 => string.Empty,
            1 => list[0],
            _ => string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1],
        };
    }

    // ---- the editor's steps ----

    /// <summary>The gaps "after it's done" steps through: days to a week, weeks to a month, months to a year, then years.</summary>
    private static readonly (Repeat Unit, int Every)[] Ladder =
    [
        .. Enumerable.Range(1, 6).Select(n => (Repeat.Daily, n)),
        .. Enumerable.Range(1, 3).Select(n => (Repeat.Weekly, n)),
        .. Enumerable.Range(1, 11).Select(n => (Repeat.Monthly, n)),
        .. Enumerable.Range(1, 5).Select(n => (Repeat.Yearly, n)),
    ];

    /// <summary>One step up or down the ladder of gaps, staying put at either end.</summary>
    public static ForewordTask StepAfterDone(ForewordTask task, int direction)
    {
        var at = Array.FindIndex(Ladder, rung => rung.Unit == task.Repeat && rung.Every == Math.Max(1, task.Every));
        if (at < 0)
        {
            // A gap off the ladder (eight weeks, typed as a sentence): step from the nearest rung below it.
            at = Ladder.Count(rung => Add(DateOnly.MinValue, rung.Unit, rung.Every) <= Add(DateOnly.MinValue, task.Repeat, Math.Max(1, task.Every))) - 1;
            at = Math.Max(0, at);
        }

        var (unit, every) = Ladder[Math.Clamp(at + Math.Sign(direction), 0, Ladder.Length - 1)];
        return task with { Repeat = unit, Every = every };
    }

    /// <summary>The line under the editor's form: the next three times it prints, so a rule that isn't what was meant shows itself.</summary>
    public static string NextLine(ForewordTask task, DateOnly today, AwayPause? away = null)
    {
        // A day the owner is away and the task waits for them says so, since it comes round and does not print.
        string Said(DateOnly day) => away is not null && TaskAway.Waits(task, away, day) ? Short(day) + " waits" : Short(day);

        var next = Next(task, today, 3);
        if (task.FromDone)
        {
            return $"Next: {Said(next[0])}, then {Interval(task)} after you check it off";
        }

        return next.Count == 0
            ? "It doesn’t come up in the next four years."
            : "Next: " + string.Join(" · ", next.Select(Said));
    }

    /// <summary>The editor's Last done row for a rule counted from its last tick.</summary>
    public static string LastDone(ForewordTask task) => task.DoneOn is { } done
        ? "Checked off on the page, " + Short(done)
        : task.Starts is { } starts ? "Not checked off yet; counting from " + Short(starts) : "Not checked off yet";

    // not copy: a date format
    private static string Short(DateOnly day) => day.ToString("ddd d MMM", Invariant);
}
