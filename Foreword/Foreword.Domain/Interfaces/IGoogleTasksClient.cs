using Foreword.Domain.Models;

namespace Foreword.Domain.Interfaces;

/// <summary>
/// Google Tasks, read only. Foreword owns its tasks: this is asked once, to bring what was there
/// across, and nothing is ever written back (<c>GoogleTasksAreReadOnlyTests</c>).
/// </summary>
public interface IGoogleTasksClient
{
    // The user's own outstanding tasks across their task lists.
    Task<IReadOnlyList<TodoItem>> GetMyTasks();
}
