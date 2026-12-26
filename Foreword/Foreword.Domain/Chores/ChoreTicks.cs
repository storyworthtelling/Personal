using Foreword.Domain.Tasks;

namespace Foreword.Domain.Chores;

/// <summary>
/// Which chores a read-back tick means. The page prints a chore by its title, so a tick is read by its title, and
/// it can only mean a chore that was on that person's page for the day: nobody's tick reaches another person's chore.
/// </summary>
public static class ChoreTicks
{
    /// <returns>The ids of the chores ticked, one chore to a tick, in the order they were ticked.</returns>
    public static IReadOnlyList<string> Match(
        IReadOnlyList<SharedChore> chores, DateOnly date, string personId, HouseholdAway away, IEnumerable<string> tickedTitles)
    {
        var printed = ChoreLines.For(chores, date, personId, away).Select(line => line.Task).ToList();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var found = new List<string>();

        foreach (var title in tickedTitles.Select(t => t.Trim()))
        {
            var match = printed.FirstOrDefault(task =>
                !taken.Contains(task.Id) && string.Equals(task.Title.Trim(), title, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                taken.Add(match.Id);
                found.Add(match.Id);
            }
        }

        return found;
    }
}
