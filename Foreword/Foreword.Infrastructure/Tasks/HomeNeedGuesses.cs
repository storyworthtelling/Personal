using Foreword.Domain.Chores;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Chores;

namespace Foreword.Infrastructure.Tasks;

/// <summary>What a round of guesses did, for its one log line.</summary>
public sealed record HomeNeedRun(int Asked, int Answered)
{
    public string LogLine() => $"NEEDS HOME asked about {Asked}, answered {Answered}"; // not copy: a log line
}

/// <summary>
/// Guesses "Needs you at home" for the tasks nobody has answered for (the owner's ruling: Claude guesses, I fix): the
/// owner's own on every phone, and the shared chores on the owner's phone alone, so two phones never answer differently.
/// An answer the owner gave is never touched.
/// </summary>
public sealed class HomeNeedGuesses(ITaskStore store, IHomeNeedReader reader)
{
    /// <param name="chores">The shared file, on the phone that answers for the chores.</param>
    public async Task<HomeNeedRun?> RunAsync(ChoreFile? chores, CancellationToken cancellationToken)
    {
        var tasks = store.All().Where(HomeNeeds.Unasked).ToList();
        var shared = chores is null
            ? []
            : (await chores.ReadAsync(cancellationToken)).Chores.Where(chore => chore.Task.NeedsHome is null).ToList();
        var titles = tasks.Select(task => task.Title).Concat(shared.Select(chore => chore.Task.Title)).Take(HomeNeeds.Most).ToList();
        if (titles.Count == 0)
        {
            return null;
        }

        var answers = await reader.ReadAsync(titles, cancellationToken);
        foreach (var (place, needsHome) in answers.OrderBy(answer => answer.Key))
        {
            // Read again before each save: the owner may have answered or deleted one while Claude was asked.
            if (place < tasks.Count)
            {
                if (store.All().FirstOrDefault(task => task.Id == tasks[place].Id) is { NeedsHome: null } now)
                {
                    store.Save(HomeNeeds.Guessed(now, needsHome));
                }
            }
            else if ((await chores!.ReadAsync(cancellationToken)).Chores.FirstOrDefault(chore => chore.Id == shared[place - tasks.Count].Id)
                is { Task.NeedsHome: null } chore)
            {
                await chores.SaveAsync(chore with { Task = HomeNeeds.Guessed(chore.Task, needsHome) }, cancellationToken);
            }
        }

        return new HomeNeedRun(titles.Count, answers.Count);
    }
}
