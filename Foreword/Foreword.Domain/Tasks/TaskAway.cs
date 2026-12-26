using System.Globalization;
using Foreword.Domain.Chores;

namespace Foreword.Domain.Tasks;

/// <summary>A task or shared chore waiting for its person to come home, and the day it is back.</summary>
public sealed record WaitingAtHome(string Id, string Title, DateOnly Back, bool Shared)
{
    public string Line => $"{Title} · back {AwayWords.Day(Back)}";
}

/// <summary>
/// What waits while its person is away (the owner's rulings): a repeating or smart task that needs them at home. A once
/// task still prints. For a shared chore, any kind waits or goes to whoever is home, because the work is at the house.
/// </summary>
public static class TaskAway
{
    /// <summary>Until someone has said, a task is taken to need home, which is what an away day always did.</summary>
    public static bool NeedsHome(ForewordTask task) => task.NeedsHome ?? true;

    /// <summary>Whether the owner's own task sits out <paramref name="day"/>.</summary>
    public static bool Waits(ForewordTask task, AwayPause away, DateOnly day) =>
        task.Kind != TaskKind.Once && away.PauseRecurring && NeedsHome(task) && away.Covers(day);

    /// <summary>The owner's own tasks that would have printed between today and the end of the trip, soonest back first.</summary>
    public static IReadOnlyList<WaitingAtHome> Tasks(IReadOnlyList<ForewordTask> tasks, AwayPause away, DateOnly today) =>
        away.UntilOn(today) is not { } until
            ? []
            : Sorted(tasks
                .Where(task => !task.CompletedInGoogle && Waits(task, away, today))
                .Select(task => Waiting(task, today, until, shared: false)));

    /// <summary>
    /// The shared chores that are <paramref name="personId"/>'s and nobody at home has taken, while that person is away.
    /// </summary>
    public static IReadOnlyList<WaitingAtHome> Chores(IReadOnlyList<SharedChore> chores, HouseholdAway away, string? personId, DateOnly today)
    {
        if (personId is null || away.UntilOn(personId, today) is not { } until)
        {
            return [];
        }

        var jobs = chores.Where(chore => chore.ParentId is not null).Select(chore => chore.ParentId!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Sorted(chores
            .Where(chore => !jobs.Contains(chore.Id) && !chore.IsDoneOn(today) && chore.IsFor(personId, today) && NeedsHome(chore.Task))
            .Select(chore => Waiting(chore.Task, today, until, shared: true)));
    }

    private static WaitingAtHome? Waiting(ForewordTask task, DateOnly today, DateOnly until, bool shared)
    {
        if (ComesUp(task, today) is not { } first || first > until || ComesUp(task, until.AddDays(1)) is not { } back)
        {
            return null;
        }

        return new WaitingAtHome(task.Id, task.Title, back, shared);
    }

    /// <summary>
    /// The first day from <paramref name="from"/> on that a task could print. A smart task picks its day from the forecast,
    /// so for one it is the first day of its window in season.
    /// </summary>
    private static DateOnly? ComesUp(ForewordTask task, DateOnly from) => task.Kind switch
    {
        TaskKind.Once => task.Due is { } due && due > from ? due : from,
        TaskKind.Rule => Recurrence.Next(task, from, 1) is [var next, ..] ? next : null,
        _ => Enumerable.Range(0, 366).Select(from.AddDays).Where(day => TaskPlacement.InItsWindow(task, day)).Cast<DateOnly?>().FirstOrDefault(),
    };

    private static IReadOnlyList<WaitingAtHome> Sorted(IEnumerable<WaitingAtHome?> waiting) =>
        [.. waiting.OfType<WaitingAtHome>().OrderBy(item => item.Back).ThenBy(item => item.Title, StringComparer.OrdinalIgnoreCase)];
}

/// <summary>The away screens' words.</summary>
public static class AwayWords
{
    // not copy: a date format
    public static string Day(DateOnly day) => day.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    /// <summary>The Tasks screen's line on a day away, or null at home.</summary>
    public static string? Status(AwayPause away, DateOnly today) =>
        away.UntilOn(today) is { } until ? "Away until " + Day(until) : null;

    /// <summary>A found trip's second line on the Away page.</summary>
    public static string Trip(AwayTrip trip) =>
        $"{Day(trip.From)} to {Day(trip.Until)} · {(trip.IsBooking ? "a hotel booking" : "an all-day event")}";

    /// <summary>The line under "Needs you at home": whose answer it is, and what it means.</summary>
    public static string NeedsHome(ForewordTask task)
    {
        var means = TaskAway.NeedsHome(task) ? "While you’re away it waits." : "While you’re away it still prints.";
        return task.NeedsHomeGuessed ? "Foreword’s guess. " + means : means;
    }

    /// <summary>The same line for a shared chore, which somebody at home takes on.</summary>
    public static string ChoreNeedsHome(ForewordTask task)
    {
        var means = TaskAway.NeedsHome(task) ? "Whoever is home takes it on while the other is away." : "It stays with whoever has it, away or not.";
        return task.NeedsHomeGuessed ? "Foreword’s guess. " + means : means;
    }

    /// <summary>Two or three of the tasks that wait, so the switch says what it is about.</summary>
    public static string Examples(IEnumerable<ForewordTask> tasks) =>
        string.Join(", ", tasks.Where(task => task.Kind != TaskKind.Once && TaskAway.NeedsHome(task)).Select(task => task.Title).Take(3));
}
