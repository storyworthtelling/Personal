using Foreword.Domain.Tasks;

namespace Foreword.Domain.Chores;

/// <summary>
/// A task in the shared section: one the household does between them. The task itself is an
/// ordinary <see cref="ForewordTask"/> (kind, minutes, when), so a chore is not a second kind of
/// thing; what is added is who it is for, whether it is done, and whether it is a piece of a bigger
/// chore.
/// </summary>
public sealed record SharedChore
{
    public required ForewordTask Task { get; init; }

    public string Id => Task.Id;

    /// <summary>The chore this is a piece of, when a big job was broken down.</summary>
    public string? ParentId { get; init; }

    /// <summary>The household person it is for, as the household file names them. Nobody until it is planned.</summary>
    public string? AssigneeId { get; init; }

    /// <summary>Who has it while the person it is for is away, through <see cref="StandInUntil"/>. It goes back by itself.</summary>
    public string? StandInId { get; init; }

    /// <summary>The stand-in's last day with it.</summary>
    public DateOnly? StandInUntil { get; init; }

    /// <summary>Whose it is on a day: the stand-in's until their last day with it, else the person it is for.</summary>
    public string? PersonOn(DateOnly date) => StoodInOn(date) ? StandInId : AssigneeId;

    public bool StoodInOn(DateOnly date) => StandInId is not null && StandInUntil is { } until && date <= until;

    public bool IsFor(string personId, DateOnly date) => string.Equals(PersonOn(date), personId, StringComparison.OrdinalIgnoreCase);

    /// <summary>The day it was last ticked off.</summary>
    public DateOnly? DoneOn { get; init; }

    /// <summary>
    /// A once chore stays done. A repeating one is done for the day it was ticked and due again the
    /// next, so it never reads as finished for good.
    /// </summary>
    public bool IsDoneOn(DateOnly date) => Task.Kind == TaskKind.Once ? DoneOn is not null : DoneOn == date;
}

/// <summary>The things that happen to a chore, as pure edits.</summary>
public static class SharedChores
{
    public static SharedChore Complete(SharedChore chore, DateOnly date) => chore with { DoneOn = date };

    /// <summary>Assigning and declining are one move: the chore goes to whoever is named.</summary>
    public static SharedChore Assign(SharedChore chore, string personId) =>
        chore with { AssigneeId = personId, StandInId = null, StandInUntil = null };

    /// <summary>Lends it to somebody at home until the person it is for is back.</summary>
    public static SharedChore StandIn(SharedChore chore, string personId, DateOnly until) =>
        chore with { StandInId = personId, StandInUntil = until };

    public static SharedChore GiveBack(SharedChore chore) => chore with { StandInId = null, StandInUntil = null };

    public static IReadOnlyList<SharedChore> SubTasksOf(SharedChore parent, IReadOnlyList<SharedChore> all) =>
        [.. all.Where(chore => string.Equals(chore.ParentId, parent.Id, StringComparison.OrdinalIgnoreCase))];

    /// <summary>
    /// What is still to do of it on <paramref name="date"/>: the open pieces' minutes when it has
    /// pieces, else its own estimate.
    /// </summary>
    public static int MinutesLeft(SharedChore chore, IReadOnlyList<SharedChore> all, DateOnly date)
    {
        var pieces = SubTasksOf(chore, all);
        return pieces.Count == 0
            ? TaskMinutes.For(chore.Task)
            : pieces.Where(piece => !piece.IsDoneOn(date)).Sum(piece => TaskMinutes.For(piece.Task));
    }
}
