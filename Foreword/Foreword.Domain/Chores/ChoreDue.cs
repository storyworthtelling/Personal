using Foreword.Domain.Tasks;

namespace Foreword.Domain.Chores;

/// <summary>Which chores are asking to be done on a day: the ones the task rules print, not yet ticked off.</summary>
public static class ChoreDue
{
    public static IReadOnlyList<SharedChore> On(IReadOnlyList<SharedChore> chores, DateOnly date, Func<DateOnly, int> dryHours, AwayPause away)
    {
        var printed = TaskPlacement.ForToday([.. chores.Select(chore => chore.Task)], date, dryHours, away)
            .Select(item => item.Task.Id)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return [.. chores.Where(chore => printed.Contains(chore.Id) && !chore.IsDoneOn(date))];
    }
}
