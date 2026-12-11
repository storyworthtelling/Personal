using Foreword.Domain.Tasks;
using Storyworthtelling.Time;

namespace Foreword.Domain.Chores;

/// <summary>One line of the Tasks screen's shared section.</summary>
public sealed record ChoreRow(string Id, string Title, string Minutes, string For, bool IsPiece, bool Done);

/// <summary>The shared section as the Tasks screen draws it: jobs with their pieces beneath, done ones last.</summary>
public static class ChoreListing
{
    public static IReadOnlyList<ChoreRow> Rows(IReadOnlyList<SharedChore> chores, IReadOnlyDictionary<string, string> names, DateOnly date)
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
            rows.Add(Row(top, chores, names, date, isPiece: false));
            foreach (var piece in SharedChores.SubTasksOf(top, chores).OrderBy(piece => piece.Task.Title, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(Row(piece, chores, names, date, isPiece: true));
            }
        }

        return rows;
    }

    private static ChoreRow Row(SharedChore chore, IReadOnlyList<SharedChore> all, IReadOnlyDictionary<string, string> names, DateOnly date, bool isPiece)
    {
        var done = chore.IsDoneOn(date);
        var who = done ? "Done"
            : chore.AssigneeId is { } id && names.TryGetValue(id, out var name) ? "For " + name
            : "Not planned yet";
        var minutes = isPiece ? TaskMinutes.For(chore.Task) : SharedChores.MinutesLeft(chore, all, date);
        return new ChoreRow(chore.Id, chore.Task.Title, Quantities.Minutes(minutes), who, isPiece, done);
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
        Task = new ForewordTask { Id = id, Title = title.Trim(), Kind = TaskKind.Once, Minutes = Math.Clamp(minutes, 1, 240) },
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
