using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChorePlannerTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateOnly Saturday = new(2026, 12, 19);

    private static DateTime At(DateOnly day, int hour, int minute = 0) => day.ToDateTime(new TimeOnly(hour, minute));

    private static SharedChore Chore(string id, int minutes, string? assignee = null, string? parent = null, TaskKind kind = TaskKind.Once, DateOnly? due = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = kind, Minutes = minutes, Due = due },
        AssigneeId = assignee,
        ParentId = parent,
    };

    private static PersonDay Person(string id, DateOnly day, params TimeBlock[] gaps) => new(id, ChoreCaps.None, [.. gaps]);

    private static TimeBlock Gap(DateOnly day, int fromHour, int toHour) => new(At(day, fromHour), At(day, toHour));

    [Fact]
    public void ThreeShortChoresFillOneGapBackToBack()
    {
        var chores = new[] { Chore("a", 10), Chore("b", 10), Chore("c", 10) };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 19))]);

        var block = Assert.Single(plan.Blocks);
        Assert.Equal("sam", block.PersonId);
        Assert.Equal(At(Monday, 17), block.Start);
        Assert.Equal(At(Monday, 17, 30), block.End);
        Assert.Equal(["a", "b", "c"], block.Chores.Select(c => c.Id));
        Assert.Empty(plan.Unplanned);
    }

    [Fact]
    public void TheDaysCapStopsTheFilling()
    {
        var chores = new[] { Chore("a", 15), Chore("b", 15), Chore("c", 15) };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal(["a", "b"], Assert.Single(plan.Blocks).Chores.Select(c => c.Id));
        var left = Assert.Single(plan.Unplanned);
        Assert.Equal("c", left.Chore.Id);
        Assert.Equal(NotPlanned.OverTheCap, left.Why);
    }

    [Fact]
    public void NoMoreThanThreeChoresAPersonADay()
    {
        var chores = new[] { Chore("a", 5), Chore("b", 5), Chore("c", 5), Chore("d", 5) };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal(3, Assert.Single(plan.Blocks).Chores.Count);
        Assert.Equal(NotPlanned.OverTheCap, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void ADayWithNoGapAddsNothing()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10)], [Person("sam", Monday)]);

        Assert.Empty(plan.Blocks);
        Assert.Equal(NotPlanned.NoRoom, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void AChoreThatDoesNotFitAnyGapIsLeftForAnotherDay()
    {
        var plan = ChorePlanner.Plan(Saturday, [Chore("a", 45)], [Person("sam", Saturday, Gap(Saturday, 9, 9) with { End = At(Saturday, 9, 30) })]);

        Assert.Empty(plan.Blocks);
        Assert.Equal(NotPlanned.NoRoom, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void ABigJobWaitsForTheWeekendBecauseOfTheCap()
    {
        var chores = new[] { Chore("mow", 45) };

        var weekday = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 20))]);
        var weekend = ChorePlanner.Plan(Saturday, chores, [Person("sam", Saturday, Gap(Saturday, 9, 12))]);

        Assert.Empty(weekday.Blocks);
        Assert.Equal(NotPlanned.TooBigForTheDay, Assert.Single(weekday.Unplanned).Why);
        Assert.Equal(["mow"], Assert.Single(weekend.Blocks).Chores.Select(c => c.Id));
    }

    [Fact]
    public void ACapOfZeroMeansNoChoresThatDay()
    {
        var sam = new PersonDay("sam", ChoreCaps.None.With("sam", DayOfWeek.Monday, 0), [Gap(Monday, 17, 20)]);

        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10)], [sam]);

        Assert.Empty(plan.Blocks);
        Assert.Equal(NotPlanned.TooBigForTheDay, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void AChoreStaysWithWhoeverItIsAssignedTo()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10, assignee: "lee")],
            [Person("sam", Monday, Gap(Monday, 17, 20)), Person("lee", Monday, Gap(Monday, 18, 19))]);

        var block = Assert.Single(plan.Blocks);
        Assert.Equal("lee", block.PersonId);
    }

    [Fact]
    public void AnAssignedChoreIsNotMovedToTheOtherPersonWhenTheirDayIsFull()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10, assignee: "lee")],
            [Person("sam", Monday, Gap(Monday, 17, 20)), Person("lee", Monday)]);

        Assert.Empty(plan.Blocks);
        Assert.Equal(NotPlanned.NoRoom, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void UnassignedChoresGoToWhoeverHasTheMostRoom()
    {
        var sam = new PersonDay("sam", ChoreCaps.None.With("sam", DayOfWeek.Monday, 20), [Gap(Monday, 17, 20)]);
        var lee = new PersonDay("lee", ChoreCaps.None.With("lee", DayOfWeek.Monday, 60), [Gap(Monday, 17, 20)]);

        var plan = ChorePlanner.Plan(Monday, [Chore("a", 15)], [sam, lee]);

        Assert.Equal("lee", Assert.Single(plan.Blocks).PersonId);
        Assert.Equal("lee", plan.Assignments["a"]);
    }

    [Fact]
    public void UnassignedChoresAreSharedOutAsTheRoomRunsDown()
    {
        var chores = new[] { Chore("a", 20), Chore("b", 20), Chore("c", 20), Chore("d", 20) };
        var sam = new PersonDay("sam", ChoreCaps.None.With("sam", DayOfWeek.Monday, 40), [Gap(Monday, 17, 20)]);
        var lee = new PersonDay("lee", ChoreCaps.None.With("lee", DayOfWeek.Monday, 40), [Gap(Monday, 17, 20)]);

        var plan = ChorePlanner.Plan(Monday, chores, [sam, lee]);

        Assert.Equal(2, plan.Blocks.Count);
        Assert.All(plan.Blocks, block => Assert.Equal(2, block.Chores.Count));
        Assert.Empty(plan.Unplanned);
    }

    [Fact]
    public void AChoreAssignedToNobodyWeKnowIsOpenToAnyone()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 10, assignee: "gone")], [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal("sam", Assert.Single(plan.Blocks).PersonId);
    }

    [Fact]
    public void ADoneChoreIsNotPlanned()
    {
        var done = SharedChores.Complete(Chore("a", 10), Monday);

        var plan = ChorePlanner.Plan(Monday, [done], [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Empty(plan.Blocks);
        Assert.Empty(plan.Unplanned);
    }

    [Fact]
    public void ARepeatingChoreDoneTodayIsSkippedButNotOnceItIsAnotherDay()
    {
        var done = SharedChores.Complete(Chore("bins", 10, kind: TaskKind.Rule), Monday);
        var gaps = Gap(Monday.AddDays(1), 17, 20);

        var today = ChorePlanner.Plan(Monday, [done], [Person("sam", Monday, Gap(Monday, 17, 20))]);
        var tomorrow = ChorePlanner.Plan(Monday.AddDays(1), [done], [Person("sam", Monday.AddDays(1), gaps)]);

        Assert.Empty(today.Blocks);
        Assert.Single(tomorrow.Blocks);
    }

    [Fact]
    public void AChoreWithPiecesIsPlannedByItsOpenPiecesNotItself()
    {
        var parent = Chore("garage", 120);
        var doneOne = SharedChores.Complete(Chore("shelves", 15, parent: "garage"), Monday);
        var chores = new[] { parent, doneOne, Chore("boxes", 15, parent: "garage"), Chore("floor", 15, parent: "garage") };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal(["boxes", "floor"], Assert.Single(plan.Blocks).Chores.Select(c => c.Id));
        Assert.DoesNotContain(plan.Unplanned, left => left.Chore.Id == "garage");
    }

    [Fact]
    public void PiecesOfOneJobCanGoToDifferentPeople()
    {
        var chores = new[] { Chore("garage", 60), Chore("boxes", 20, parent: "garage", assignee: "sam"), Chore("floor", 20, parent: "garage", assignee: "lee") };

        var plan = ChorePlanner.Plan(Monday, chores,
            [Person("sam", Monday, Gap(Monday, 17, 20)), Person("lee", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal(2, plan.Blocks.Count);
        Assert.Equal("sam", plan.Assignments["boxes"]);
        Assert.Equal("lee", plan.Assignments["floor"]);
    }

    [Fact]
    public void TheOldestOutstandingChoreComesFirst()
    {
        var chores = new[] { Chore("new", 15, due: Monday), Chore("old", 15, due: Monday.AddDays(-5)), Chore("undated", 15) };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 17, 20))]);

        Assert.Equal(["old", "new"], Assert.Single(plan.Blocks).Chores.Select(c => c.Id));
        Assert.Equal("undated", Assert.Single(plan.Unplanned).Chore.Id);
    }

    [Fact]
    public void OneBigGapIsPreferredToTwoSmallOnes()
    {
        var chores = new[] { Chore("a", 15), Chore("b", 15) };

        var plan = ChorePlanner.Plan(Monday, chores, [Person("sam", Monday, Gap(Monday, 8, 9) with { End = At(Monday, 8, 20) }, Gap(Monday, 17, 19))]);

        var block = Assert.Single(plan.Blocks);
        Assert.Equal(At(Monday, 17), block.Start);
        Assert.Equal(2, block.Chores.Count);
    }

    [Fact]
    public void AtMostTwoGapsAreUsedADay()
    {
        var chores = new[] { Chore("a", 20), Chore("b", 20), Chore("c", 20) };
        var sam = new PersonDay("sam", ChoreCaps.None.With("sam", DayOfWeek.Saturday, 120),
            [new TimeBlock(At(Saturday, 8), At(Saturday, 8, 20)), new TimeBlock(At(Saturday, 10), At(Saturday, 10, 20)), new TimeBlock(At(Saturday, 14), At(Saturday, 14, 20))]);

        var plan = ChorePlanner.Plan(Saturday, chores, [sam]);

        Assert.Equal(2, plan.Blocks.Count);
        Assert.Equal(NotPlanned.NoRoom, Assert.Single(plan.Unplanned).Why);
    }

    [Fact]
    public void ABlockOnlyCoversTheTimeItsChoresNeed()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("a", 20)], [Person("sam", Monday, Gap(Monday, 17, 20))]);

        var block = Assert.Single(plan.Blocks);
        Assert.Equal(TimeSpan.FromMinutes(20), block.End - block.Start);
        Assert.Equal(20, block.Minutes);
    }

    [Fact]
    public void ThePlanForTheSameDayIsTheSameEveryTime()
    {
        var chores = new[] { Chore("a", 10), Chore("b", 10), Chore("c", 10) };
        var people = new[] { Person("sam", Monday, Gap(Monday, 17, 20)), Person("lee", Monday, Gap(Monday, 17, 20)) };

        var first = ChorePlanner.Plan(Monday, chores, people);
        var second = ChorePlanner.Plan(Monday, chores, people);

        Assert.Equal(first.Assignments, second.Assignments);
        Assert.Equal(first.Blocks.Select(b => (b.PersonId, b.Start)), second.Blocks.Select(b => (b.PersonId, b.Start)));
    }

    [Fact]
    public void AChoreThatNeedsHomeGoesToWhoeverIsHomeWithinTheirMinutes()
    {
        var gap = Gap(Monday, 17, 19);
        var sam = Person("sam", Monday, gap) with { Away = true };
        var bins = Chore("bins", 10, assignee: "sam");
        var call = bins with { Task = bins.Task with { Id = "call", NeedsHome = false } };

        var plan = ChorePlanner.Plan(Monday, [bins, call], [sam, Person("lee", Monday, gap)]);

        Assert.Equal("lee", plan.Assignments["bins"]);
        Assert.Equal("sam", plan.Assignments["call"]);
        Assert.Equal(NotPlanned.TooBigForTheDay, Assert.Single(ChorePlanner.Plan(Monday, [Chore("big", 45, "sam")], [sam, Person("lee", Monday, gap)]).Unplanned).Why);
    }

    [Fact]
    public void WithEverybodyAwayItWaits()
    {
        var plan = ChorePlanner.Plan(Monday, [Chore("bins", 10, "sam")], [Person("sam", Monday, Gap(Monday, 17, 19)) with { Away = true }]);

        Assert.Empty(plan.Blocks);
        Assert.Equal(NotPlanned.NobodyHome, Assert.Single(plan.Unplanned).Why);
    }
}
