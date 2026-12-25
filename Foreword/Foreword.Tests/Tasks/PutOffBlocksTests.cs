using Foreword.Domain.Chores;
using Foreword.Domain.Document;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Chores;
using Foreword.Infrastructure.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>The morning's put-off step: a block placed once, followed when moved, gone once the task is checked off.</summary>
public class PutOffBlocksTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);
    private static readonly DateTime Morning = Today.ToDateTime(new TimeOnly(5, 0));

    private sealed class Store(params ForewordTask[] tasks) : ITaskStore
    {
        public List<ForewordTask> Tasks { get; } = [.. tasks];
        public IReadOnlyList<ForewordTask> All() => Tasks;
        public void Save(ForewordTask task) { Tasks.RemoveAll(t => t.Id == task.Id); Tasks.Add(task); }
        public void Delete(string id) => Tasks.RemoveAll(t => t.Id == id);
        public AwayPause Away { get; set; } = AwayPause.None;
        public bool GoogleAbsorbed { get; set; }
    }

    private sealed class Calendar : ITaskTimeCalendar
    {
        public List<ExistingTaskTime> Held { get; } = [];
        public List<string> Writes { get; } = [];
        public Task<IReadOnlyList<ExistingTaskTime>> ReadAsync(string calendarId, DateOnly from, DateOnly to) => Task.FromResult<IReadOnlyList<ExistingTaskTime>>([.. Held]);
        public Task CreateAsync(string calendarId, TaskTimeBlock block)
        {
            Writes.Add($"create {block.Key} {block.Start:HH:mm}");
            Held.Add(new ExistingTaskTime("e" + Held.Count, block.Key, block.Start, block.End, block.Summary, block.Description));
            return Task.CompletedTask;
        }
        public Task UpdateAsync(string calendarId, string eventId, TaskTimeBlock block) { Writes.Add($"update {eventId} {block.Start:HH:mm}"); return Task.CompletedTask; }
        public Task DeleteAsync(string calendarId, string eventId) { Writes.Add("delete " + eventId); return Task.CompletedTask; }
    }

    private static ForewordTask Once(string id, int putOff, DateTime? blockAt = null, DateOnly? doneOn = null) => new()
    {
        Id = id, Title = "Call the plumber", Kind = TaskKind.Once, Minutes = 30, PutOff = putOff, BlockAt = blockAt, DoneOn = doneOn,
    };

    private static CalendarEvent Busy(int h1, int h2) => new()
    {
        Title = "Work", Start = Today.ToDateTime(new TimeOnly(h1, 0)), End = Today.ToDateTime(new TimeOnly(h2, 0)),
    };

    private static PutOffBlocks Blocks(Store store, Calendar calendar, string? calendarId = "me@example.com") =>
        new(store, calendar, () => calendarId, _ => Task.FromResult<IReadOnlyList<CalendarEvent>>([Busy(7, 17)]), () => Morning, () => null);

    [Fact]
    public async Task TheThirdMorningGetsTheFirstGapAfterTheDaysThings()
    {
        var store = new Store(Once("t1", 3));
        var calendar = new Calendar();

        var report = await Blocks(store, calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Equal(["create fw-put-off:t1 17:00"], calendar.Writes);
        Assert.Equal(Today.ToDateTime(new TimeOnly(17, 0)), store.Tasks.Single().BlockAt);
        Assert.Equal(["Call the plumber at 5:00 pm"], report.Blocked);
    }

    [Fact]
    public async Task FewerMorningsGetNothing()
    {
        var calendar = new Calendar();

        await Blocks(new Store(Once("t1", 2)), calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Empty(calendar.Writes);
    }

    /// <summary>The owner moved the block to Friday: Foreword follows it and never puts it back.</summary>
    [Fact]
    public async Task AMovedBlockIsFollowedNotMoved()
    {
        var friday = Today.AddDays(2).ToDateTime(new TimeOnly(9, 0));
        var store = new Store(Once("t1", 3, Today.ToDateTime(new TimeOnly(17, 0))));
        var calendar = new Calendar();
        calendar.Held.Add(new ExistingTaskTime("e9", PutOffs.Key("t1"), friday, friday.AddMinutes(30), "Call the plumber", ""));

        await Blocks(store, calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Empty(calendar.Writes);
        Assert.Equal(friday, store.Tasks.Single().BlockAt);
    }

    [Fact]
    public async Task CheckingItOffRemovesTheBlock()
    {
        var at = Today.ToDateTime(new TimeOnly(17, 0));
        var store = new Store(Once("t1", 3, at, doneOn: Today.AddDays(-1)));
        var calendar = new Calendar();
        calendar.Held.Add(new ExistingTaskTime("e9", PutOffs.Key("t1"), at, at.AddMinutes(30), "Call the plumber", ""));

        await Blocks(store, calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Equal(["delete e9"], calendar.Writes);
        Assert.Null(store.Tasks.Single().BlockAt);
    }

    /// <summary>A block whose day passed with the task still open is given today instead, the same event moved on.</summary>
    [Fact]
    public async Task APassedBlockIsMovedToToday()
    {
        var yesterday = Today.AddDays(-1).ToDateTime(new TimeOnly(17, 0));
        var store = new Store(Once("t1", 4, yesterday));
        var calendar = new Calendar();
        calendar.Held.Add(new ExistingTaskTime("e9", PutOffs.Key("t1"), yesterday, yesterday.AddMinutes(30), "Call the plumber", ""));

        await Blocks(store, calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Equal(["update e9 17:00"], calendar.Writes);
    }

    [Fact]
    public async Task TwoTasksDoNotShareAGap()
    {
        var store = new Store(Once("a", 3), Once("b", 3));
        var calendar = new Calendar();

        await Blocks(store, calendar).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Equal(["create fw-put-off:a 17:00", "create fw-put-off:b 17:30"], calendar.Writes);
    }

    [Fact]
    public async Task WithNoCalendarNothingIsWritten()
    {
        var calendar = new Calendar();

        var report = await Blocks(new Store(Once("t1", 3)), calendar, calendarId: null).RunAsync(Today, ReadBackReport.Nothing);

        Assert.Empty(calendar.Writes);
        Assert.Empty(report.Blocked);
    }

    [Fact]
    public void UncheckedLinesCountAMorning()
    {
        var store = new Store(Once("t1", 2), Once("t2", 0) with { Kind = TaskKind.Rule }, Once("t3", 0));
        var shown = new ChecklistShown(Today.AddDays(-1),
        [
            new ChecklistLine("t1", "Call the plumber", false),
            new ChecklistLine("t2", "Vitamins", false),
            new ChecklistLine("t3", "Post the parcel", false),
            new ChecklistLine("c1", "Wipe the counters", true),
        ]);

        PutOffBlocks.Count(store, shown, ticked: [shown.Lines[2]]);

        Assert.Equal(3, store.Tasks.Single(t => t.Id == "t1").PutOff);
        Assert.Equal(0, store.Tasks.Single(t => t.Id == "t2").PutOff);
        Assert.Equal(0, store.Tasks.Single(t => t.Id == "t3").PutOff);
    }
}
