using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;

namespace Foreword.Infrastructure.Tasks;

/// <summary>Whether an edit landed, and what to say when it did not.</summary>
public readonly record struct TaskSaveResult(bool Saved, string Message)
{
    public static TaskSaveResult Ok { get; } = new(true, string.Empty);
}

/// <summary>
/// Where an edit goes. Foreword owns every task, so every edit lands on this phone and nothing is
/// written to Google Tasks, which was read once and absorbed (<see cref="GoogleTaskAbsorber"/>).
/// </summary>
public class TaskEditor(ITaskStore store)
{
    public TaskSaveResult Save(ForewordTask task)
    {
        store.Save(task);
        return TaskSaveResult.Ok;
    }

    public TaskSaveResult Delete(ForewordTask task)
    {
        store.Delete(task.Id);
        return TaskSaveResult.Ok;
    }
}
