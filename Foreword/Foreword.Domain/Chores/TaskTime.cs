namespace Foreword.Domain.Chores;

/// <summary>
/// One Task time event as it should stand on a calendar. <see cref="Key"/> is what finds it again,
/// kept on the event itself, so a plan that runs twice writes one event and a block that moves is the
/// same event moved.
/// </summary>
public sealed record TaskTimeBlock(string Key, string PersonId, DateTime Start, DateTime End, string Summary, string Description)
{
    public const string Title = "Task time";
}

/// <summary>A Task time event as the calendar holds it.</summary>
public sealed record ExistingTaskTime(string EventId, string Key, DateTime Start, DateTime End, string Summary, string Description);

public static class TaskTimeKey
{
    /// <summary>The name of the private property on a calendar event that carries the key.</summary>
    public const string Property = "foreword-task-time";

    public static string For(string personId, DateOnly date, int place) =>
        $"fw-task-time:{personId.ToLowerInvariant()}:{date:yyyy-MM-dd}:{place}";
}

public static class TaskTimeBlocks
{
    /// <summary>A day's plan as events: one per stretch, the chores and their minutes in the notes.</summary>
    public static IReadOnlyList<TaskTimeBlock> From(ChoreDayPlan plan) =>
    [
        .. plan.Blocks
            .GroupBy(block => block.PersonId, StringComparer.OrdinalIgnoreCase)
            .SelectMany(person => person
                .OrderBy(block => block.Start)
                .Select((block, place) => new TaskTimeBlock(
                    TaskTimeKey.For(block.PersonId, plan.Date, place),
                    block.PersonId,
                    block.Start,
                    block.End,
                    TaskTimeBlock.Title,
                    string.Join('\n', block.Chores.Select(chore => $"{chore.Task.Title} ({Foreword.Domain.Tasks.TaskMinutes.For(chore.Task)} min)"))))),
    ];
}

public sealed record TaskTimeUpdate(string EventId, TaskTimeBlock Block);

public sealed record TaskTimeChanges(IReadOnlyList<TaskTimeBlock> Create, IReadOnlyList<TaskTimeUpdate> Update, IReadOnlyList<string> Delete)
{
    public bool IsEmpty => Create.Count == 0 && Update.Count == 0 && Delete.Count == 0;
}

/// <summary>What has to change on a calendar for it to hold the plan: the plan against what is there, by key.</summary>
public static class TaskTimeSync
{
    public static TaskTimeChanges Plan(IReadOnlyList<TaskTimeBlock> desired, IReadOnlyList<ExistingTaskTime> held)
    {
        var wanted = desired.ToDictionary(block => block.Key, StringComparer.Ordinal);
        var kept = new Dictionary<string, ExistingTaskTime>(StringComparer.Ordinal);
        var delete = new List<string>();

        foreach (var existing in held)
        {
            // A key held twice is a half-finished run: keep the first, and the rest go.
            if (!wanted.ContainsKey(existing.Key) || !kept.TryAdd(existing.Key, existing))
            {
                delete.Add(existing.EventId);
            }
        }

        var create = new List<TaskTimeBlock>();
        var update = new List<TaskTimeUpdate>();
        foreach (var block in desired)
        {
            if (!kept.TryGetValue(block.Key, out var there))
            {
                create.Add(block);
            }
            else if (there.Start != block.Start || there.End != block.End || there.Summary != block.Summary || there.Description != block.Description)
            {
                update.Add(new TaskTimeUpdate(there.EventId, block));
            }
        }

        return new TaskTimeChanges(create, update, delete);
    }
}
