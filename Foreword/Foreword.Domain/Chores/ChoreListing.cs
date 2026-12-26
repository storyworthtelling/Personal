using Foreword.Domain.Tasks;
using Storyworthtelling.Time;

namespace Foreword.Domain.Chores;

/// <summary>One line of the Tasks screen's shared section.</summary>
public sealed record ChoreRow(string Id, string Title, string Minutes, string For, bool IsPiece, bool Done, string? About = null);

/// <summary>The shared section as the Tasks screen draws it: jobs with their pieces beneath, done ones last.</summary>
public static class ChoreListing
{
    public static IReadOnlyList<ChoreRow> Rows(IReadOnlyList<SharedChore> chores, IReadOnlyDictionary<string, string> names, DateOnly date, string? me = null)
    {
        var ids = chores.Select(chore => chore.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tops = chores
            .Where(chore => chore.ParentId is null || !ids.Contains(chore.ParentId))
            .OrderBy(chore => chore.IsDoneOn(date) && SharedChores.SubTasksOf(chore, chores).Count == 0 ? 1 : 0)
            .ThenBy(chore => chore.Task.Due ?? DateOnly.MaxValue)
            .ThenBy(chore => chore.Task.Title, StringComparer.OrdinalIgnoreCase);

        var rows = new List<ChoreRow>();
        foreach (var top in tops)
        {
            rows.Add(Row(top, chores, names, date, isPiece: false, me));
            foreach (var piece in SharedChores.SubTasksOf(top, chores).OrderBy(piece => piece.Task.Title, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(Row(piece, chores, names, date, isPiece: true, me));
            }
        }

        return rows;
    }

    private static ChoreRow Row(SharedChore chore, IReadOnlyList<SharedChore> all, IReadOnlyDictionary<string, string> names, DateOnly date, bool isPiece, string? me)
    {
        var done = chore.IsDoneOn(date);
        var who = done ? "Done"
            : Whose(chore, names, date, me);
        var minutes = isPiece ? TaskMinutes.For(chore.Task) : SharedChores.MinutesLeft(chore, all, date);
        return new ChoreRow(chore.Id, chore.Task.Title, Quantities.Minutes(minutes), who, isPiece, done, chore.Task.About);
    }

    /// <summary>Who has it: the person it is for, or the one at home standing in for them.</summary>
    private static string Whose(SharedChore chore, IReadOnlyDictionary<string, string> names, DateOnly date, string? me)
    {
        if (chore.PersonOn(date) is not { } id || !names.TryGetValue(id, out var name))
        {
            return "Not planned yet";
        }

        if (!chore.StoodInOn(date))
        {
            return "For " + name;
        }

        return string.Equals(chore.AssigneeId, me, StringComparison.OrdinalIgnoreCase)
            ? name + " has it while you’re away"
            : chore.AssigneeId is { } away && names.TryGetValue(away, out var other)
                ? $"For {name} while {other} is away"
                : "For " + name;
    }
}


/// <summary>Making chores: from a read task, and breaking one down.</summary>
public static class ChoreMaking
{
    public static SharedChore From(ForewordTask task) => new() { Task = task };

    /// <summary>A piece sits under the top job; a piece of a piece joins its siblings, so a job is two levels deep at most.</summary>
    public static SharedChore Piece(SharedChore under, string title, int minutes, string id) => new()
    {
        ParentId = under.ParentId ?? under.Id,
        Task = new ForewordTask { Id = id, Title = title.Trim(), Kind = TaskKind.Once, Minutes = Math.Clamp(minutes, 1, 240), NeedsHome = under.Task.NeedsHome, NeedsHomeGuessed = under.Task.NeedsHomeGuessed },
    };
}

/// <summary>The caps screen's steps: a quarter hour at a time, 0 meaning no chores that day.</summary>
public static class ChoreCapSteps
{
    public const int Step = 15;

    public static int Next(int minutes, bool up) =>
        up ? Math.Min(ChoreCaps.Longest, ((minutes / Step) + 1) * Step)
           : Math.Max(0, minutes % Step == 0 ? minutes - Step : (minutes / Step) * Step);
}
