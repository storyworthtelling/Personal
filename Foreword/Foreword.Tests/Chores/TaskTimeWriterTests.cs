using Foreword.Domain.Chores;
using Foreword.Infrastructure.Chores;
using Xunit;

namespace Foreword.Tests.Chores;

public class TaskTimeWriterTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static DateTime At(int hour) => Monday.ToDateTime(new TimeOnly(hour, 0));

    private static TaskTimeBlock Block(string key, int from, int to) => new(key, "sam", At(from), At(to), TaskTimeBlock.Title, "Chore a");

    private sealed class FakeCalendar : ITaskTimeCalendar
    {
        public List<ExistingTaskTime> Held { get; } = [];
        public List<string> Log { get; } = [];
        public string? FailOn { get; set; }
        public bool FailRead { get; set; }
        private int next = 1;

        public Task<IReadOnlyList<ExistingTaskTime>> ReadAsync(string calendarId, DateOnly from, DateOnly to)
        {
            if (FailRead)
            {
                throw new InvalidOperationException("the calendar would not open");
            }

            return Task.FromResult<IReadOnlyList<ExistingTaskTime>>([.. Held]);
        }

        public Task CreateAsync(string calendarId, TaskTimeBlock block)
        {
            Log.Add("create " + block.Key);
            Fail("create " + block.Key);
            Held.Add(new ExistingTaskTime("e" + next++, block.Key, block.Start, block.End, block.Summary, block.Description));
            return Task.CompletedTask;
        }

        public Task UpdateAsync(string calendarId, string eventId, TaskTimeBlock block)
        {
            Log.Add("update " + eventId);
            Fail("update " + eventId);
            Held[Held.FindIndex(h => h.EventId == eventId)] = new ExistingTaskTime(eventId, block.Key, block.Start, block.End, block.Summary, block.Description);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string calendarId, string eventId)
        {
            Log.Add("delete " + eventId);
            Fail("delete " + eventId);
            Held.RemoveAll(h => h.EventId == eventId);
            return Task.CompletedTask;
        }

        private void Fail(string what)
        {
            if (what == FailOn)
            {
                throw new InvalidOperationException("refused " + what);
            }
        }
    }

    [Fact]
    public async Task ASecondRunWithTheSamePlanWritesNothing()
    {
        var calendar = new FakeCalendar();
        var writer = new TaskTimeWriter(calendar);

        await writer.SyncAsync("cal", Monday, Monday, [Block("k0", 17, 18)]);
        calendar.Log.Clear();
        await writer.SyncAsync("cal", Monday, Monday, [Block("k0", 17, 18)]);

        Assert.Empty(calendar.Log);
        Assert.Single(calendar.Held);
    }

    [Fact]
    public async Task APlanThatMovesTheBlockUpdatesItAndAnEmptyPlanRemovesIt()
    {
        var calendar = new FakeCalendar();
        var writer = new TaskTimeWriter(calendar);
        await writer.SyncAsync("cal", Monday, Monday, [Block("k0", 17, 18)]);

        await writer.SyncAsync("cal", Monday, Monday, [Block("k0", 18, 19)]);
        Assert.Equal(At(18), Assert.Single(calendar.Held).Start);

        await writer.SyncAsync("cal", Monday, Monday, []);
        Assert.Empty(calendar.Held);
    }

    [Fact]
    public async Task DeletesRunFirstSoAFailedCreateCannotStarveThem()
    {
        var calendar = new FakeCalendar();
        calendar.Held.Add(new ExistingTaskTime("old", "k9", At(8), At(9), TaskTimeBlock.Title, ""));
        calendar.FailOn = "create k0";

        var failure = await Assert.ThrowsAsync<TaskTimeWriteException>(() => new TaskTimeWriter(calendar).SyncAsync("cal", Monday, Monday, [Block("k0", 17, 18)]));

        Assert.Equal("delete old", calendar.Log[0]);
        Assert.DoesNotContain(calendar.Held, h => h.EventId == "old");
        Assert.Contains("k0", failure.Message);
    }

    [Fact]
    public async Task OneFailedWriteDoesNotStopTheRestAndIsReportedAfterward()
    {
        var calendar = new FakeCalendar { FailOn = "create k0" };

        var failure = await Assert.ThrowsAsync<TaskTimeWriteException>(
            () => new TaskTimeWriter(calendar).SyncAsync("cal", Monday, Monday, [Block("k0", 8, 9), Block("k1", 17, 18)]));

        Assert.Contains("create k1", calendar.Log);
        Assert.Single(calendar.Held);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
    }

    [Fact]
    public async Task AnUnreadableCalendarWritesNothingAndSaysSo()
    {
        var calendar = new FakeCalendar { FailRead = true };

        var failure = await Assert.ThrowsAsync<TaskTimeWriteException>(() => new TaskTimeWriter(calendar).SyncAsync("cal", Monday, Monday, [Block("k0", 17, 18)]));

        Assert.Empty(calendar.Log);
        Assert.IsType<InvalidOperationException>(failure.InnerException);
    }
}
