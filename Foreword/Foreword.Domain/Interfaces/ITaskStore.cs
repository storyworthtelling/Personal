using Foreword.Domain.Tasks;

namespace Foreword.Domain.Interfaces;

/// <summary>
/// Foreword's own tasks — the rules and smart tasks Google Tasks cannot express — and the away
/// pause.
///
/// <para>Every kind of task is here, once tasks included. Google Tasks was absorbed once and is not
/// written; Foreword owns the list.</para>
/// </summary>
public interface ITaskStore
{
    IReadOnlyList<ForewordTask> All();

    void Save(ForewordTask task);

    void Delete(string id);

    AwayPause Away { get; set; }

    /// <summary>
    /// Whether Google Tasks has been read and brought across. It happens once: from then on Foreword
    /// owns every task and Google is neither read nor written.
    /// </summary>
    bool GoogleAbsorbed { get; set; }
}
