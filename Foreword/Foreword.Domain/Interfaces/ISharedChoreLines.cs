using Foreword.Domain.Tasks;

namespace Foreword.Domain.Interfaces;

/// <summary>The shared chores that are this phone's person's today, as lines for their page.</summary>
public interface ISharedChoreLines
{
    Task<IReadOnlyList<PrintedTask>> ForAsync(DateOnly date, AwayPause away);
}
