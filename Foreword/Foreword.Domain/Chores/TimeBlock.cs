using Foreword.Domain.Models;

namespace Foreword.Domain.Chores;

/// <summary>A stretch of one day, from a start to an end.</summary>
public readonly record struct TimeBlock(DateTime Start, DateTime End)
{
    public TimeSpan Length => End - Start;

    public int Minutes => (int)Length.TotalMinutes;
}

/// <summary>The part of the day chores may be put in: from morning until the children's bedtime.</summary>
public readonly record struct DayWindow(TimeOnly Start, TimeOnly End)
{
    public static readonly TimeOnly DefaultStart = new(7, 0);
    public static readonly TimeOnly DefaultEnd = new(20, 0);

    /// <summary>Ends at bedtime. With none set, or one before the day has begun, it ends at the usual hour.</summary>
    public static DayWindow For(TimeOnly? bedtime) =>
        new(DefaultStart, bedtime is { } end && end > DefaultStart ? end : DefaultEnd);
}

/// <summary>The times nobody may be given chores: the dinner hour.</summary>
public static class ProtectedWindows
{
    public static IReadOnlyList<TimeBlock> Dinner(DateOnly date, TimeOnly start, TimeSpan length)
    {
        var from = date.ToDateTime(start);
        var endOfDay = date.AddDays(1).ToDateTime(TimeOnly.MinValue);
        var until = from + length;
        return [new TimeBlock(from, until > endOfDay ? endOfDay : until)];
    }
}

/// <summary>When a person is not free, read from their calendar.</summary>
public static class BusyTimes
{
    /// <summary>
    /// Timed events and work blocks, clipped to the day. Our own Task time blocks are not busy, or a
    /// plan could never move the block it wrote. An all-day entry or a day off says nothing
    /// about the hours inside it, so it takes none of them.
    /// </summary>
    public static IReadOnlyList<TimeBlock> From(IEnumerable<CalendarEvent> events, DateOnly date)
    {
        var dayStart = date.ToDateTime(TimeOnly.MinValue);
        var dayEnd = dayStart.AddDays(1);
        return
        [
            .. events
                .Where(e => !e.IsAllDay && e.Kind != EventKind.OffDay && (e.TaskTimeKey is not { } key || Foreword.Domain.Tasks.PutOffs.TaskIdOf(key) is not null))
                .Select(e => new TimeBlock(e.Start < dayStart ? dayStart : e.Start, e.End > dayEnd ? dayEnd : e.End))
                .Where(block => block.End > block.Start)
                .OrderBy(block => block.Start),
        ];
    }
}

/// <summary>The free stretches of a day.</summary>
public static class GapFinder
{
    /// <summary>Anything shorter is not worth walking away from the day for (owner's ruling).</summary>
    public static readonly TimeSpan MinimumGap = TimeSpan.FromMinutes(15);

    public static IReadOnlyList<TimeBlock> Find(DateOnly date, DayWindow window, IEnumerable<TimeBlock> busy, TimeSpan minimum)
    {
        var from = date.ToDateTime(window.Start);
        var until = date.ToDateTime(window.End);
        var gaps = new List<TimeBlock>();
        var cursor = from;

        foreach (var block in busy.OrderBy(b => b.Start))
        {
            if (block.End <= cursor)
            {
                continue;
            }

            if (block.Start >= until)
            {
                break;
            }

            if (block.Start > cursor)
            {
                gaps.Add(new TimeBlock(cursor, block.Start));
            }

            cursor = block.End;
        }

        if (cursor < until)
        {
            gaps.Add(new TimeBlock(cursor, until));
        }

        return [.. gaps.Where(gap => gap.Length >= minimum)];
    }

    /// <summary>What is left of the gaps from <paramref name="now"/> on: a block cannot be put in the past.</summary>
    public static IReadOnlyList<TimeBlock> After(IEnumerable<TimeBlock> gaps, DateTime now, TimeSpan minimum) =>
    [
        .. gaps
            .Where(gap => gap.End > now)
            .Select(gap => gap.Start < now ? gap with { Start = now } : gap)
            .Where(gap => gap.Length >= minimum),
    ];
}
