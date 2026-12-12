using Foreword.Domain.Tasks;

namespace Foreword.Domain.Interfaces;

/// <summary>The shared chores that are this phone's person's today, as lines for their page.</summary>
public interface ISharedChoreLines
{
    Task<IReadOnlyList<PrintedTask>> ForAsync(DateOnly date, AwayPause away);

    /// <summary>A chore ticked on the page of <paramref name="date"/>: done for that day, in the shared chore file.</summary>
    Task CompleteAsync(string choreId, DateOnly date);
}
