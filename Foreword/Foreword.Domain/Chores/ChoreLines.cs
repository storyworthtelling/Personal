using Foreword.Domain.Tasks;

namespace Foreword.Domain.Chores;

/// <summary>The chores on one person's page for a day.</summary>
public static class ChoreLines
{
    /// <summary>
    /// What is assigned to <paramref name="personId"/>, due, and not yet ticked off: an unfinished chore keeps printing until it is
    /// done (a repeating one once, however long it was missed). A job broken into pieces prints its pieces, each naming the job.
    /// While they are away, one that needs somebody at home is left off.
    /// </summary>
    public static IReadOnlyList<PrintedTask> For(IReadOnlyList<SharedChore> chores, DateOnly date, string personId, HouseholdAway away)
    {
        var jobs = chores.ToDictionary(chore => chore.Id, StringComparer.OrdinalIgnoreCase);
        var hasPieces = chores.Where(chore => chore.ParentId is not null).Select(chore => chore.ParentId!).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var gone = away.IsAway(personId, date);

        return
        [
            .. ChoreDue.On(chores, date, _ => 0)
                .Where(chore => chore.IsFor(personId, date) && !hasPieces.Contains(chore.Id))
                .Where(chore => !(gone && TaskAway.NeedsHome(chore.Task)))
                .OrderBy(chore => chore.Task.Due ?? DateOnly.MaxValue)
                .ThenBy(chore => chore.Task.Title, StringComparer.OrdinalIgnoreCase)
                .Select(chore => new PrintedTask(chore.Task, Note(chore, jobs))),
        ];
    }

    private static string Note(SharedChore chore, Dictionary<string, SharedChore> jobs)
    {
        var minutes = $"{TaskMinutes.For(chore.Task)} min";
        return chore.ParentId is { } parent && jobs.TryGetValue(parent, out var job)
            ? $"{minutes} · part of {job.Task.Title}"
            : chore.Task.About is { } about ? $"{minutes} · {about}" : minutes;
    }
}
