using System.Globalization;
using Foreword.Domain.Chores;
using Storyworthtelling.Time;

namespace Foreword.Domain.Tasks;

/// <summary>
/// A once task printed three mornings without a check gets a time on the owner's calendar (Release 2, the owner's
/// approved mock-up): in the first gap of the coming day that holds it. The block is created once and never moved
/// by Foreword, so the owner moving it keeps it moved; checking the task off removes it. Repeating tasks and shared
/// chores never get one.
/// </summary>
public static class PutOffs
{
    /// <summary>How many mornings unchecked earn a block.</summary>
    public const int Mornings = 3;

    // not copy: the calendar key's prefix
    private const string Prefix = "fw-put-off:";

    public static string Key(string taskId) => Prefix + taskId;

    public static string? TaskIdOf(string key) => key.StartsWith(Prefix, StringComparison.Ordinal) ? key[Prefix.Length..] : null;

    /// <summary>One more morning printed and not checked off; null for anything that isn't an open once task.</summary>
    public static ForewordTask? Counted(ForewordTask task) =>
        task is { Kind: TaskKind.Once, DoneOn: null, CompletedInGoogle: false } ? task with { PutOff = task.PutOff + 1 } : null;

    /// <summary>Put off long enough and holding no block still to come.</summary>
    public static bool Due(ForewordTask task, DateOnly today) =>
        task is { Kind: TaskKind.Once, DoneOn: null, CompletedInGoogle: false }
        && task.PutOff >= Mornings
        && (task.BlockAt is not { } at || DateOnly.FromDateTime(at) < today);

    /// <summary>The task's minutes at the start of the first gap long enough, or nothing when no gap holds it.</summary>
    public static TimeBlock? Place(IEnumerable<TimeBlock> gaps, int minutes)
    {
        var length = TimeSpan.FromMinutes(Math.Max(minutes, 1));
        foreach (var gap in gaps.OrderBy(gap => gap.Start))
        {
            if (gap.Length >= length)
            {
                return new TimeBlock(gap.Start, gap.Start + length);
            }
        }

        return null;
    }

    /// <summary>"Today 5:15 pm · put off 3 mornings" on the post-it; just how long when the block has passed or there is none.</summary>
    public static string? Line(ForewordTask task, DateOnly today)
    {
        if (task.PutOff < Mornings)
        {
            return null;
        }

        var mornings = $"put off {task.PutOff} mornings";
        if (task.BlockAt is not { } at || DateOnly.FromDateTime(at) < today)
        {
            return char.ToUpperInvariant(mornings[0]) + mornings[1..];
        }

        var day = DateOnly.FromDateTime(at);
        var when = day == today ? "Today"
            : day == today.AddDays(1) ? "Tomorrow"
            : at.ToString("ddd", CultureInfo.InvariantCulture); // not copy: a weekday format
        return $"{when} {TimeFormats.Clock12(at)} · {mornings}";
    }
}
