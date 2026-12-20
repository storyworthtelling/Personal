using System.Globalization;
using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;

namespace Foreword.Domain.Post;

/// <summary>Whether Post sent a task for this phone's own list or a chore for the shared one.</summary>
public enum PostWorkKind
{
    Task,
    Chore,
}

/// <summary>
/// A message Post turned into a task or a chore (Release 2, the owner's approved boards 8 and 9). Post's frozen contract is
/// <c>FocusPhone/Codex.Domain/Post/MessageWork.cs</c>; the owner read it back and tapped Add before it was sent, so it is
/// kept as it came. An event never arrives here: Post writes it to the calendar Foreword prints.
/// </summary>
public sealed record PostWork(string Id, PostWorkKind Kind, string Title, DateOnly? Day, TaskBand? Band, int? Minutes)
{
    /// <summary>Reads the broadcast's extras; any part that won't read drops the whole thing, so nothing half-read is kept.</summary>
    public static PostWork? Read(string? id, string? kind, string? title, string? day, string? band, int? minutes)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        PostWorkKind? what = kind switch
        {
            "task" => PostWorkKind.Task, // not copy: wire words
            "chore" => PostWorkKind.Chore, // not copy: wire words
            _ => null,
        };
        if (what is null)
        {
            return null;
        }

        DateOnly? due = null;
        if (day is not null)
        {
            if (!DateOnly.TryParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return null;
            }
            due = parsed;
        }

        TaskBand? when = null;
        if (band is not null)
        {
            when = band switch
            {
                "morning" => TaskBand.Morning, // not copy: wire words
                "day" => TaskBand.DuringTheDay, // not copy: wire words
                "evening" => TaskBand.Evening, // not copy: wire words
                _ => (TaskBand?)null,
            };
            if (when is null)
            {
                return null;
            }
        }

        return new PostWork(id.Trim(), what.Value, title.Trim(), due, when, minutes is >= 1 and <= 240 ? minutes : null);
    }

    /// <summary>A task on this phone's own list: a once task, kept under an id of its own so a second send is the same task.</summary>
    public static ForewordTask TaskFor(PostWork work) => new()
    {
        Id = "post-" + work.Id, // not copy: an id
        Title = work.Title,
        Kind = TaskKind.Once,
        Due = work.Day,
        When = work.Band,
        Minutes = work.Minutes,
        Written = work.Title,
    };

    /// <summary>A chore on the shared list, for nobody until the morning plans it.</summary>
    public static SharedChore ChoreFor(PostWork work) => ChoreMaking.From(TaskFor(work));
}
