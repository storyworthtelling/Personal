using System.Text;
using System.Text.Json;
using Foreword.Domain.Tasks;

namespace Foreword.Domain.Document;

/// <summary>One line the checklist printed: a task of the owner's, or a shared chore.</summary>
public sealed record ChecklistLine(string Id, string Title, bool Chore);

/// <summary>
/// What a morning's checklist printed, kept so the next morning's read of that page can say which boxes the pen ticked.
/// The page itself is the only tick control Foreword has, so a tick nobody reads is a task that prints forever.
/// </summary>
public sealed record ChecklistShown(DateOnly Date, IReadOnlyList<ChecklistLine> Lines)
{
    /// <summary>The owner's tasks first, then the shared chores, as the page lists them.</summary>
    public static ChecklistShown From(DateOnly date, IReadOnlyList<PrintedTask> tasks, IReadOnlyList<PrintedTask> shared) =>
        new(date,
        [
            .. tasks.Select(printed => new ChecklistLine(printed.Task.Id, printed.Task.Title, Chore: false)),
            .. shared.Select(printed => new ChecklistLine(printed.Task.Id, printed.Task.Title, Chore: true)),
        ]);
}

/// <summary>Which of the lines a page printed the pen ticked.</summary>
public static class ChecklistTicks
{
    /// <summary>The page's lines, numbered, for the reader to answer by number.</summary>
    public static string Question(ChecklistShown shown)
    {
        var question = new StringBuilder("The checklist printed these lines, each with an empty box beside it:\n");
        for (var i = 0; i < shown.Lines.Count; i++)
        {
            question.Append(i + 1).Append(". ").Append(shown.Lines[i].Title).Append('\n');
        }

        return question.Append("Which boxes are checked?").ToString();
    }

    /// <summary>
    /// The lines the reply says are ticked. A number never printed, a repeat or anything that is not a whole number is
    /// ignored, and a reply of any other shape ticks nothing: a box is only ever ticked on a clear mark.
    /// </summary>
    public static IReadOnlyList<ChecklistLine> Parse(string reply, ChecklistShown shown)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            if (!document.RootElement.TryGetProperty("checked", out var ticked) || ticked.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var lines = new List<ChecklistLine>();
            foreach (var item in ticked.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number)
                    && number >= 1 && number <= shown.Lines.Count && !lines.Contains(shown.Lines[number - 1]))
                {
                    lines.Add(shown.Lines[number - 1]);
                }
            }

            return lines;
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

/// <summary>What a tick does to one of the owner's own tasks.</summary>
public static class TaskTicks
{
    /// <summary>
    /// A once task ticked is done on the day of its page, and never prints again. A rule counted from when it was
    /// last done restarts its clock from the tick. Any other repeating task has nothing to close: it comes round again
    /// on its own day whether or not it was ticked, so null.
    /// </summary>
    public static ForewordTask? Close(ForewordTask task, DateOnly day) => task switch
    {
        { Kind: TaskKind.Once, DoneOn: null } => task with { DoneOn = day },
        { Kind: TaskKind.Rule, FromDone: true } when task.DoneOn is not { } done || done < day => task with { DoneOn = day },
        _ => null,
    };
}
