using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class SharedChoreTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static SharedChore Chore(string id, TaskKind kind = TaskKind.Once, int? minutes = null, string? parent = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = kind, Minutes = minutes },
        ParentId = parent,
    };

    [Fact]
    public void ANewChoreIsUnassignedAndNotDone()
    {
        var chore = Chore("a");

        Assert.Null(chore.AssigneeId);
        Assert.False(chore.IsDoneOn(Monday));
    }

    [Fact]
    public void ACompletedOnceChoreStaysDone()
    {
        var done = SharedChores.Complete(Chore("a"), Monday);

        Assert.True(done.IsDoneOn(Monday));
        Assert.True(done.IsDoneOn(Monday.AddDays(30)));
    }

    /// <summary>A repeating chore is done for the day it was ticked, and is due again the next.</summary>
    [Theory]
    [InlineData(TaskKind.Rule)]
    [InlineData(TaskKind.Smart)]
    public void ARepeatingChoreIsOnlyDoneForThatDay(TaskKind kind)
    {
        var done = SharedChores.Complete(Chore("a", kind), Monday);

        Assert.True(done.IsDoneOn(Monday));
        Assert.False(done.IsDoneOn(Monday.AddDays(1)));
    }

    [Fact]
    public void AssigningAndDecliningMoveTheChoreToWhoeverIsNamed()
    {
        var mine = SharedChores.Assign(Chore("a"), "robin");
        var declined = SharedChores.Assign(mine, "sam");

        Assert.Equal("robin", mine.AssigneeId);
        Assert.Equal("sam", declined.AssigneeId);
    }

    [Fact]
    public void AParentsMinutesAreWhatIsLeftOfItsSubTasks()
    {
        var parent = Chore("clean", minutes: 90);
        var one = SharedChores.Complete(Chore("clean-1", minutes: 20, parent: "clean"), Monday);
        var two = Chore("clean-2", minutes: 25, parent: "clean");
        var three = Chore("clean-3", minutes: 15, parent: "clean");

        Assert.Equal(40, SharedChores.MinutesLeft(parent, [parent, one, two, three], Monday));
    }

    [Fact]
    public void AChoreWithNoSubTasksUsesItsOwnEstimate()
    {
        var chore = Chore("a", minutes: 25);

        Assert.Equal(25, SharedChores.MinutesLeft(chore, [chore], Monday));
    }

    [Fact]
    public void SubTasksOfListsOnlyThatParentsChildren()
    {
        var parent = Chore("clean");
        var child = Chore("clean-1", parent: "clean");
        var other = Chore("other-1", parent: "other");

        Assert.Equal(["clean-1"], SharedChores.SubTasksOf(parent, [parent, child, other]).Select(c => c.Id));
    }
}

public class ChoreCapsTests
{
    [Theory]
    [InlineData(DayOfWeek.Monday, 30)]
    [InlineData(DayOfWeek.Friday, 30)]
    [InlineData(DayOfWeek.Saturday, 90)]
    [InlineData(DayOfWeek.Sunday, 90)]
    public void WithNothingSetThereAreDefaults(DayOfWeek day, int expected)
    {
        Assert.Equal(expected, ChoreCaps.None.MinutesFor("robin", day));
    }

    [Fact]
    public void EachPersonHasTheirOwnCapForEachDay()
    {
        var caps = ChoreCaps.None.With("robin", DayOfWeek.Tuesday, 15).With("sam", DayOfWeek.Tuesday, 45);

        Assert.Equal(15, caps.MinutesFor("robin", DayOfWeek.Tuesday));
        Assert.Equal(45, caps.MinutesFor("sam", DayOfWeek.Tuesday));
        Assert.Equal(30, caps.MinutesFor("robin", DayOfWeek.Wednesday));
    }

    [Fact]
    public void ZeroMeansNoChoresThatDay()
    {
        Assert.Equal(0, ChoreCaps.None.With("robin", DayOfWeek.Thursday, 0).MinutesFor("robin", DayOfWeek.Thursday));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(9000, 480)]
    public void ACapIsKeptWithinADay(int given, int expected)
    {
        Assert.Equal(expected, ChoreCaps.None.With("robin", DayOfWeek.Monday, given).MinutesFor("robin", DayOfWeek.Monday));
    }

    [Fact]
    public void ChangingACapLeavesTheOriginalAlone()
    {
        var original = ChoreCaps.None;
        _ = original.With("robin", DayOfWeek.Monday, 5);

        Assert.Equal(30, original.MinutesFor("robin", DayOfWeek.Monday));
    }
}
