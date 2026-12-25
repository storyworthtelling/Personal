using Foreword.Domain.Chores;

namespace Foreword.Infrastructure.Chores;

/// <summary>The calendar's side of Task time: find our blocks, and write, move or remove one.</summary>
public interface ITaskTimeCalendar
{
    /// <summary>Every Task time event the calendar holds with a start inside the days.</summary>
    Task<IReadOnlyList<ExistingTaskTime>> ReadAsync(string calendarId, DateOnly from, DateOnly to);

    Task CreateAsync(string calendarId, TaskTimeBlock block);

    Task UpdateAsync(string calendarId, string eventId, TaskTimeBlock block);

    Task DeleteAsync(string calendarId, string eventId);
}

/// <summary>A Task time write that did not land, saying which. The first cause is kept.</summary>
public sealed class TaskTimeWriteException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Makes a calendar hold a plan. Reads what is there, changes only what differs, removes first (so a
/// failed create can never leave a stale block standing), and carries on past a failed write so one
/// refusal does not hold back the rest; everything that failed is said afterward. Only events carrying
/// our key are ever touched, so Constitution's workouts and the household's own events are safe.
/// One run at a time.
/// </summary>
public sealed class TaskTimeWriter(ITaskTimeCalendar calendar)
{
    private readonly SemaphoreSlim gate = new(1, 1);

    public async Task SyncAsync(string calendarId, DateOnly from, DateOnly to, IReadOnlyList<TaskTimeBlock> desired)
    {
        var outside = desired.FirstOrDefault(block => DateOnly.FromDateTime(block.Start) < from || DateOnly.FromDateTime(block.Start) > to);
        if (outside is not null)
        {
            throw new ArgumentException($"The Task time block {outside.Key} starts outside {from:yyyy-MM-dd} to {to:yyyy-MM-dd}, where the calendar is read, so a second run could not find it.", nameof(desired));
        }

        await gate.WaitAsync();
        try
        {
            IReadOnlyList<ExistingTaskTime> held;
            try
            {
                // Only chore blocks: a put-off task's block shares the property and is never this writer's to move.
                held = [.. (await calendar.ReadAsync(calendarId, from, to)).Where(existing => Foreword.Domain.Tasks.PutOffs.TaskIdOf(existing.Key) is null)];
            }
            catch (Exception failure)
            {
                throw new TaskTimeWriteException($"Task time was not written: the calendar could not be read for {from:yyyy-MM-dd} to {to:yyyy-MM-dd}.", failure);
            }

            await Apply(calendarId, TaskTimeSync.Plan(desired, held));
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task Apply(string calendarId, TaskTimeChanges changes)
    {
        var failed = new List<string>();
        Exception? first = null;

        async Task Try(string what, Func<Task> write)
        {
            try
            {
                await write();
            }
            catch (Exception failure)
            {
                failed.Add(what);
                first ??= failure;
            }
        }

        foreach (var eventId in changes.Delete)
        {
            await Try("delete " + eventId, () => calendar.DeleteAsync(calendarId, eventId));
        }

        foreach (var update in changes.Update)
        {
            await Try("update " + update.Block.Key, () => calendar.UpdateAsync(calendarId, update.EventId, update.Block));
        }

        foreach (var block in changes.Create)
        {
            await Try("create " + block.Key, () => calendar.CreateAsync(calendarId, block));
        }

        if (first is not null)
        {
            throw new TaskTimeWriteException($"Task time was only partly written; these did not land: {string.Join(", ", failed)}.", first);
        }
    }
}
