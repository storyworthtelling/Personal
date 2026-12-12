using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;

namespace Foreword.Infrastructure.Chores;

/// <summary>This phone's person's chores from the phone's own copy of the shared file (the morning has already met Drive).</summary>
public sealed class ChoreLinesSource(ChoreFile file, Func<string?> myPersonId) : ISharedChoreLines
{
    public async Task<IReadOnlyList<PrintedTask>> ForAsync(DateOnly date, AwayPause away) =>
        myPersonId() is { Length: > 0 } me
            ? ChoreLines.For((await file.ReadAsync(CancellationToken.None)).Chores, date, me, away)
            : [];

    public Task CompleteAsync(string choreId, DateOnly date) => file.CompleteAsync(choreId, date, CancellationToken.None);
}
