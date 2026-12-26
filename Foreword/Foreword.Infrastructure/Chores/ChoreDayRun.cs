using Foreword.Domain.Chores;
using Foreword.Domain.Models;

namespace Foreword.Infrastructure.Chores;

/// <summary>One person the chores are for today: where their blocks go, and what is on their calendar.</summary>
public sealed record ChoreParticipant(string PersonId, string CalendarId, IReadOnlyList<CalendarEvent> Events);

/// <summary>The household's evening, which protects dinner and ends the day.</summary>
public sealed record ChoreRhythm(TimeOnly? DinnerStart, TimeSpan? DinnerLength, TimeOnly? Bedtime)
{
    public static ChoreRhythm From(Storyworthtelling.People.HouseholdRhythm rhythm) =>
        new(rhythm.DinnerStart, rhythm.DinnerLength, rhythm.Bedtime);
}

/// <summary>What the run needs from the head: who the household's adults are and their days.</summary>
public interface IChoreDayInputs
{
    ChoreRhythm Rhythm { get; }

    Task<IReadOnlyList<ChoreParticipant>> ParticipantsAsync(DateOnly date, CancellationToken cancellationToken);
}

public enum ChoreRunOutcome
{
    /// <summary>This install planned: it assigned the chores and wrote everyone's blocks.</summary>
    Planned,

    /// <summary>The owner's install is planning; this one wrote only its own person's blocks, for what was assigned to them.</summary>
    Followed,

    /// <summary>This phone hasn't met the household, so it knows nobody's part.</summary>
    NotThisPhone,
}

public sealed record ChoreRunResult(ChoreRunOutcome Outcome, ChoreDayPlan? Plan, IReadOnlyList<string> Failures);

/// <summary>
/// One day's chores, start to finish: read the shared file, decide whether this install plans
/// (<see cref="ChoreLease"/>) or follows, plan into the gaps, save who each chore is for, and write the
/// Task time blocks. A follower plans only its own person's day for what has been assigned to them; it
/// assigns nothing and never touches an unassigned chore. A calendar that refuses is reported by name
/// and does not hold back anyone else's.
/// </summary>
public sealed class ChoreDayRun(ChoreFile file, IChoreDayInputs inputs, TaskTimeWriter writer)
{
    /// <param name="now">The household's local time, so a day's own hour compares with its calendar's.</param>
    public async Task<ChoreRunResult> RunAsync(
        DateOnly date, PlanRole role, string myPersonId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (role == PlanRole.Unknown)
        {
            return new ChoreRunResult(ChoreRunOutcome.NotThisPhone, null, []);
        }

        if (role == PlanRole.Owner)
        {
            await file.RecordOwnerBeatAsync(now, cancellationToken);
        }

        var book = await file.ReadAsync(cancellationToken);
        var plans = ChoreLease.MayPlan(role, book.OwnerLastHeard, now, ChoreLease.DefaultLength);
        var participants = await inputs.ParticipantsAsync(date, cancellationToken);
        var mine = plans
            ? participants
            : [.. participants.Where(person => string.Equals(person.PersonId, myPersonId, StringComparison.OrdinalIgnoreCase))];

        var held = plans ? await GiveBackAsync(book, date, cancellationToken) : book.Chores;
        var due = ChoreDue.On(held, date, _ => 0);
        var chores = plans
            ? due
            : [.. due.Where(chore => chore.IsFor(myPersonId, date))];

        var days = mine.Select(person => new PersonDay(person.PersonId, book.Caps, GapsFor(person, date, now.DateTime), book.Away.IsAway(person.PersonId, date))).ToList();
        var plan = ChorePlanner.Plan(date, chores, days);

        if (plans)
        {
            await SaveAssignmentsAsync(chores, plan, book.Away, cancellationToken);
        }

        var failures = await WriteAsync(date, mine, TaskTimeBlocks.From(plan));
        return new ChoreRunResult(plans ? ChoreRunOutcome.Planned : ChoreRunOutcome.Followed, plan, failures);
    }

    private IReadOnlyList<TimeBlock> GapsFor(ChoreParticipant person, DateOnly date, DateTime now)
    {
        var rhythm = inputs.Rhythm;
        var busy = BusyTimes.From(person.Events, date).ToList();
        if (rhythm.DinnerStart is { } start && rhythm.DinnerLength is { } length)
        {
            busy.AddRange(ProtectedWindows.Dinner(date, start, length));
        }

        var gaps = GapFinder.Find(date, DayWindow.For(rhythm.Bedtime), busy, GapFinder.MinimumGap);
        return date == DateOnly.FromDateTime(now) ? GapFinder.After(gaps, now, GapFinder.MinimumGap) : gaps;
    }

    /// <summary>A chore lent to somebody goes back as soon as the person it is for is home, though the trip was to be longer.</summary>
    private async Task<IReadOnlyList<SharedChore>> GiveBackAsync(ChoreBook book, DateOnly date, CancellationToken cancellationToken)
    {
        var held = new List<SharedChore>();
        foreach (var chore in book.Chores)
        {
            if (!chore.StoodInOn(date) || (chore.AssigneeId is { } id && book.Away.IsAway(id, date)))
            {
                held.Add(chore);
                continue;
            }

            var back = SharedChores.GiveBack(chore);
            await file.SaveAsync(back, cancellationToken);
            held.Add(back);
        }

        return held;
    }

    /// <summary>
    /// Saves who has each chore. One whose own person is away is only lent, until the day they are back; it stays theirs.
    /// </summary>
    private async Task SaveAssignmentsAsync(
        IReadOnlyList<SharedChore> chores, ChoreDayPlan plan, HouseholdAway away, CancellationToken cancellationToken)
    {
        foreach (var chore in chores)
        {
            if (!plan.Assignments.TryGetValue(chore.Id, out var person)
                || string.Equals(chore.AssigneeId, person, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var changed = chore.AssigneeId is { } theirs && away.UntilOn(theirs, date: plan.Date) is { } until
                ? SharedChores.StandIn(chore, person, until)
                : SharedChores.Assign(chore, person);
            if (changed != chore)
            {
                await file.SaveAsync(changed, cancellationToken);
            }
        }
    }

    private async Task<IReadOnlyList<string>> WriteAsync(DateOnly date, IReadOnlyList<ChoreParticipant> people, IReadOnlyList<TaskTimeBlock> blocks)
    {
        var failures = new List<string>();
        foreach (var person in people)
        {
            var theirs = blocks.Where(block => string.Equals(block.PersonId, person.PersonId, StringComparison.OrdinalIgnoreCase)).ToList();
            try
            {
                await writer.SyncAsync(person.CalendarId, date, date, theirs);
            }
            catch (TaskTimeWriteException failure)
            {
                failures.Add($"{person.PersonId}: {failure.Message} ({failure.InnerException?.Message})");
            }
        }

        return failures;
    }
}
