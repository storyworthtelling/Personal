using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;

namespace Foreword.Infrastructure.Tasks;

/// <summary>
/// Brings Google Tasks across, once. After that Foreword owns every task and Google is neither read
/// nor written, so the list there can be deleted whenever the owner is ready.
///
/// <para>Each task keeps Google's id as its provenance (<see cref="ForewordTask.GoogleTaskId"/>) and
/// is given an id of its own made from it, so running this twice, or after a half-finished run, can
/// never bring one in twice. A failed read marks nothing: the next run looks again.</para>
/// </summary>
public class GoogleTaskAbsorber(IGoogleTasksClient google, ITaskStore store)
{
    public async Task AbsorbOnce()
    {
        if (store.GoogleAbsorbed)
        {
            return;
        }

        var items = await google.GetMyTasks();

        var known = store.All()
            .Select(task => task.GoogleTaskId)
            .Where(id => !string.IsNullOrEmpty(id))
            .ToHashSet(StringComparer.Ordinal);

        foreach (var item in items.Where(item => !item.Completed && !known.Contains(item.Id)))
        {
            store.Save(new ForewordTask
            {
                Id = "google-" + item.Id,
                GoogleTaskId = item.Id,
                Title = item.Title,
                Kind = TaskKind.Once,
                Due = item.Due,
            });
        }

        store.GoogleAbsorbed = true;
    }
}
