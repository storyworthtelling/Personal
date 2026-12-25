using System.Globalization;
using Foreword.Domain.Chores;
using Foreword.Domain.Document;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Chores;

namespace Foreword.Infrastructure.Tasks;

/// <summary>
/// The morning's put-off step (Release 2, the owner's approved mock-up). Run after yesterday's page has been read and
/// before The Day is composed, so a new block prints. On the owner's own calendar, keyed by the task
/// (<see cref="PutOffs.Key"/>) under the Task time property: a block whose task is done or gone is removed, a block the
/// owner moved is followed, and an open task put off long enough with no block still to come is given the first gap
/// of today that holds it (a block whose day passed is the same event moved on). Never a reason the morning fails.
/// </summary>
public sealed class PutOffBlocks(
    ITaskStore store,
    ITaskTimeCalendar calendar,
    Func<string?> ownerCalendarId,
    Func<DateOnly, Task<IReadOnlyList<CalendarEvent>>> ownerDay,
    Func<DateTime> now,
    Func<TimeOnly?> bedtime)
{
    /// <summary>The lines yesterday's page printed and the pen left unchecked: each open once task counts a morning.</summary>
    public static void Count(ITaskStore store, ChecklistShown shown, IReadOnlyList<ChecklistLine> ticked)
    {
        var tasks = store.All();
        foreach (var line in shown.Lines.Where(line => !line.Chore && !ticked.Contains(line)))
        {
            if (tasks.FirstOrDefault(task => task.Id == line.Id) is { } task && PutOffs.Counted(task) is { } counted)
            {
                store.Save(counted);
            }
        }
    }

    /// <summary>What this morning did, counts only.</summary>
    public string LastLine { get; private set; } = string.Empty;

    public async Task<ReadBackReport> RunAsync(DateOnly today, ReadBackReport report)
    {
        if (ownerCalendarId() is not { Length: > 0 } calendarId)
        {
            LastLine = "PUT OFF no calendar";
            return report;
        }

        firstFailure = null;
        var held = (await calendar.ReadAsync(calendarId, today.AddDays(-14), today.AddDays(60)))
            .Where(existing => PutOffs.TaskIdOf(existing.Key) is not null)
            .GroupBy(existing => existing.Key)
            .ToDictionary(group => group.Key, group => group.First());
        var removed = 0;
        var placed = 0;
        var failed = 0;

        foreach (var (key, existing) in held)
        {
            var task = store.All().FirstOrDefault(task => task.Id == PutOffs.TaskIdOf(key));
            if (task is null || task.DoneOn is not null || task.CompletedInGoogle)
            {
                if (await Try(() => calendar.DeleteAsync(calendarId, existing.EventId)))
                {
                    removed++;
                    if (task is not null)
                    {
                        store.Save(task with { BlockAt = null });
                    }
                }
                else
                {
                    failed++;
                }
            }
            else if (task.BlockAt != existing.Start)
            {
                store.Save(task with { BlockAt = existing.Start });
            }
        }

        var due = store.All().Where(task => PutOffs.Due(task, today)).OrderBy(task => task.Title, StringComparer.Ordinal).ToList();
        if (due.Count == 0)
        {
            LastLine = Line(placed, removed, failed, 0);
            return report;
        }

        var busy = BusyTimes.From(await ownerDay(today), today).ToList();
        var unplaced = 0;
        foreach (var task in due)
        {
            var gaps = GapFinder.After(GapFinder.Find(today, DayWindow.For(bedtime()), busy, GapFinder.MinimumGap), now(), GapFinder.MinimumGap);
            if (PutOffs.Place(gaps, TaskMinutes.For(task)) is not { } slot)
            {
                unplaced++;
                continue;
            }

            var block = new TaskTimeBlock(PutOffs.Key(task.Id), string.Empty, slot.Start, slot.End, task.Title,
                string.Create(CultureInfo.InvariantCulture, $"Put off {task.PutOff} mornings. Check it off on the page and this goes."));
            var written = held.TryGetValue(block.Key, out var passed)
                ? await Try(() => calendar.UpdateAsync(calendarId, passed.EventId, block))
                : await Try(() => calendar.CreateAsync(calendarId, block));
            if (!written)
            {
                failed++;
                continue;
            }

            busy.Add(slot);
            store.Save(task with { BlockAt = slot.Start });
            report = report.WithBlock(task.Title, slot.Start);
            placed++;
        }

        LastLine = Line(placed, removed, failed, unplaced);
        return report;
    }

    private string? firstFailure;

    private string Line(int placed, int removed, int failed, int unplaced) => string.Create(CultureInfo.InvariantCulture,
        $"PUT OFF {placed} given a time, {removed} removed, {unplaced} with no gap, {failed} not written{(firstFailure is null ? "" : " (" + firstFailure + ")")}");

    // One write that the calendar refuses is that block's alone; the first failure's type is kept for the log line.
    private async Task<bool> Try(Func<Task> write)
    {
        try
        {
            await write();
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            firstFailure ??= exception.GetType().Name;
            return false;
        }
    }
}
