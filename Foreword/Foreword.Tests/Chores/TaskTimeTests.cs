using Foreword.Domain.Chores;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class TaskTimeTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    private static SharedChore Chore(string id, int minutes) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = TaskKind.Once, Minutes = minutes },
    };

    private static TaskTimeBlock Block(string key, int fromHour, int toHour, string description = "Chore a") =>
        new(key, "sam", At(fromHour), At(toHour), TaskTimeBlock.Title, description);

    private static ExistingTaskTime Held(string eventId, TaskTimeBlock block) =>
        new(eventId, block.Key, block.Start, block.End, block.Summary, block.Description);

    [Fact]
    public void TheKeyNamesPersonDayAndPlaceAndNeverChangesSpelling()
    {
        Assert.Equal("fw-task-time:sam:2026-12-14:0", TaskTimeKey.For("SAM", Monday, 0));
        Assert.Equal("fw-task-time:sam:2026-12-14:1", TaskTimeKey.For("sam", Monday, 1));
    }

    [Fact]
    public void APlanBecomesOneEventPerBlockWithTheChoresInTheNotes()
    {
        var sam = new PersonDay("sam", ChoreCaps.None, [new TimeBlock(At(17), At(19))]);
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10), Chore("b", 15)], [sam]);

        var block = Assert.Single(TaskTimeBlocks.From(plan));

        Assert.Equal("fw-task-time:sam:2026-12-14:0", block.Key);
        Assert.Equal(At(17), block.Start);
        Assert.Equal(At(17, 25), block.End);
        Assert.Equal(TaskTimeBlock.Title, block.Summary);
        Assert.Equal("Chore a (10 min)\nChore b (15 min)", block.Description);
    }

    [Fact]
    public void ABlocksPlaceInTheDayNumbersItsKey()
    {
        var sam = new PersonDay("sam", ChoreCaps.None.With("sam", DayOfWeek.Monday, 60), [new TimeBlock(At(8), At(8, 20)), new TimeBlock(At(17), At(17, 20))]);
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 20), Chore("b", 20)], [sam]);

        var keys = TaskTimeBlocks.From(plan).OrderBy(b => b.Start).Select(b => b.Key);

        Assert.Equal(["fw-task-time:sam:2026-12-14:0", "fw-task-time:sam:2026-12-14:1"], keys);
    }

    [Fact]
    public void NothingHeldMeansEverythingIsCreated()
    {
        var changes = TaskTimeSync.Plan([Block("k0", 17, 18)], []);

        Assert.Equal(["k0"], changes.Create.Select(b => b.Key));
        Assert.Empty(changes.Update);
        Assert.Empty(changes.Delete);
    }

    [Fact]
    public void WhatIsAlreadyThereAndTheSameIsLeftAlone()
    {
        var block = Block("k0", 17, 18);

        var changes = TaskTimeSync.Plan([block], [Held("e1", block)]);

        Assert.True(changes.IsEmpty);
    }

    [Fact]
    public void ABlockThatMovedIsUpdatedInPlaceNotRecreated()
    {
        var before = Block("k0", 17, 18);
        var after = Block("k0", 18, 19);

        var changes = TaskTimeSync.Plan([after], [Held("e1", before)]);

        Assert.Empty(changes.Create);
        Assert.Empty(changes.Delete);
        var update = Assert.Single(changes.Update);
        Assert.Equal("e1", update.EventId);
        Assert.Equal(after, update.Block);
    }

    [Fact]
    public void ABlockWhoseChoresChangedIsUpdated()
    {
        var before = Block("k0", 17, 18, "Chore a");
        var after = Block("k0", 17, 18, "Chore a\nChore b");

        Assert.Single(TaskTimeSync.Plan([after], [Held("e1", before)]).Update);
    }

    [Fact]
    public void ABlockNoLongerPlannedIsDeleted()
    {
        var changes = TaskTimeSync.Plan([], [Held("e1", Block("k0", 17, 18))]);

        Assert.Equal(["e1"], changes.Delete);
    }

    [Fact]
    public void ADuplicateLeftByAHalfFinishedRunIsDeletedAndOneKept()
    {
        var block = Block("k0", 17, 18);

        var changes = TaskTimeSync.Plan([block], [Held("e1", block), Held("e2", block)]);

        Assert.Equal(["e2"], changes.Delete);
        Assert.Empty(changes.Create);
        Assert.Empty(changes.Update);
    }

    [Fact]
    public void WhenOneBlockOfTwoVanishesTheLaterKeyIsFreedAndTheEarlierKept()
    {
        var first = Block("k0", 8, 9);
        var second = Block("k1", 17, 18);

        var changes = TaskTimeSync.Plan([first], [Held("e1", first), Held("e2", second)]);

        Assert.Equal(["e2"], changes.Delete);
    }

    [Fact]
    public void GapsBeforeNowAreNotOffered()
    {
        var gaps = new[] { new TimeBlock(At(8), At(9)), new TimeBlock(At(12), At(15)) };

        var left = GapFinder.After(gaps, At(13), GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(13), At(15))], left);
    }

    [Fact]
    public void AGapLeftUnderTheMinimumByNowIsDropped()
    {
        var left = GapFinder.After([new TimeBlock(At(12), At(13))], At(12, 50), GapFinder.MinimumGap);

        Assert.Empty(left);
    }

    [Fact]
    public void OurOwnBlocksAreNotBusyTime()
    {
        var events = new[]
        {
            new CalendarEvent { Title = "Dentist", Start = At(8), End = At(9) },
            new CalendarEvent { Title = "Task time", Start = At(17), End = At(18), TaskTimeKey = "fw-task-time:sam:2026-12-14:0" },
        };

        Assert.Equal([new TimeBlock(At(8), At(9))], BusyTimes.From(events, Monday));
    }

    [Fact]
    public void AnotherAppsEventInTheGapIsBusyAndTheBlockPlansAround()
    {
        // Constitution's quarter to seven run is an ordinary event to us, so no block can cover it.
        var run = new CalendarEvent { Title = "Workout", Start = At(6, 45), End = At(7, 30) };
        var window = DayWindow.For(new TimeOnly(19, 0)) with { Start = new TimeOnly(6, 30) };

        var gaps = GapFinder.Find(Monday, window, BusyTimes.From([run], Monday), GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(6, 30), At(6, 45)), new TimeBlock(At(7, 30), At(19))], gaps);
    }
}
