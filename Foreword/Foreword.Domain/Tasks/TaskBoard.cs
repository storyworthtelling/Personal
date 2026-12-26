using Foreword.Domain.Chores;
using Storyworthtelling.Time;

namespace Foreword.Domain.Tasks;

/// <summary>Which paper a post-it is cut from: the suite's yellow, Foreword's sunrise tint for a repeating task, the Tasks tab's tint for a shared chore.</summary>
public enum PostItPaper
{
    Yellow,
    Repeating,
    Shared,
}

/// <summary>One post-it on the Tasks board. <see cref="Parts"/> is how many parts of a job are left, drawn as a stack.</summary>
public sealed record TaskNote(string Id, string Title, string Line, PostItPaper Paper, bool Done, int Parts);

/// <summary>A band of the day and the post-its under it.</summary>
public sealed record BoardBand(string Heading, IReadOnlyList<TaskNote> Notes);

/// <summary>
/// The Tasks screen as a board of the suite's post-its (Phase 2 design, the owner's approved
/// mock-up): your tasks under Morning, During the day and Evening, then the shared chores. There is
/// still no tick: only the printed page closes a task, so one it ticked is struck, at the foot of its band.
/// </summary>
public static class TaskBoard
{
    private static readonly TaskBand[] Order = [TaskBand.Morning, TaskBand.DuringTheDay, TaskBand.Evening];

    public static IReadOnlyList<BoardBand> Lay(IReadOnlyList<ForewordTask> tasks, DateOnly? today = null) =>
        Order
            .Select(band => new BoardBand(
                TaskBands.Heading(band),
                tasks.Where(task => TaskBands.For(task) == band)
                    .OrderBy(task => IsDone(task) ? 1 : 0)
                    .Select(task => Note(task, today))
                    .ToList()))
            .Where(band => band.Notes.Count > 0)
            .ToList();

    /// <summary>
    /// The shared chores: a job is one post-it, its parts a stack behind it that says how many are left;
    /// a job's parts are opened from the job.
    /// </summary>
    public static IReadOnlyList<TaskNote> Shared(IReadOnlyList<ChoreRow> rows)
    {
        var notes = new List<TaskNote>();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.IsPiece)
            {
                continue;
            }

            var left = 0;
            for (var next = index + 1; next < rows.Count && rows[next].IsPiece; next++)
            {
                if (!rows[next].Done) left++;
            }

            var line = row.For + " · " + (row.About ?? row.Minutes) + (left > 0 ? " · " + Quantities.Count(left, "part", "parts") + " left" : string.Empty);
            notes.Add(new TaskNote(row.Id, row.Title, line, PostItPaper.Shared, row.Done, left));
        }

        return notes;
    }

    /// <summary>The line under a task's title: how it behaves in words, the same summary the edit form renders, and its minutes.</summary>
    public static string Line(ForewordTask task, DateOnly? today = null)
    {
        if (task.CompletedInGoogle)
        {
            return "Done in Google Tasks — won’t print";
        }

        if (task.Kind == TaskKind.Once && task.DoneOn is not null)
        {
            return "Checked off on the page — won’t print";
        }

        if (task.Unparsed)
        {
            return "Not read yet — kept as you wrote it";
        }

        // A task put off three mornings says when its time on the calendar is, in place of how it behaves.
        if (today is { } day && PutOffs.Line(task, day) is { } putOff)
        {
            return putOff;
        }

        if (task.About is { } about)
        {
            return about;
        }

        var said = TaskSummary.Rows(task).Select(row => row.Value).Append(Quantities.Minutes(TaskMinutes.For(task)));
        return string.Join(" · ", said);
    }

    private static TaskNote Note(ForewordTask task, DateOnly? today) => new(
        task.Id,
        task.Title,
        Line(task, today),
        task.Kind == TaskKind.Rule ? PostItPaper.Repeating : PostItPaper.Yellow,
        IsDone(task),
        0);

    private static bool IsDone(ForewordTask task) => task.CompletedInGoogle || (task.Kind == TaskKind.Once && task.DoneOn is not null);
}
