using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreTicksTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static SharedChore Chore(string id, string title, string? assignee = "sam", DateOnly? doneOn = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = title, Kind = TaskKind.Once },
        AssigneeId = assignee,
        DoneOn = doneOn,
    };

    [Fact]
    public void ATickedTitleFindsThatPersonsChore()
    {
        var found = ChoreTicks.Match([Chore("a", "Wipe counters"), Chore("b", "Take out bins")], Monday, "sam", HouseholdAway.None, ["  wipe COUNTERS "]);

        Assert.Equal(["a"], found);
    }

    [Fact]
    public void ATitleOnSomeoneElsesPageOrAlreadyDoneIsNotFound()
    {
        var chores = new[] { Chore("a", "Wipe counters", assignee: "lee"), Chore("b", "Take out bins", doneOn: Monday.AddDays(-1)) };

        Assert.Empty(ChoreTicks.Match(chores, Monday, "sam", HouseholdAway.None, ["Wipe counters", "Take out bins"]));
    }

    [Fact]
    public void TwoChoresWithOneTitleTakeOneTickEach()
    {
        var chores = new[] { Chore("a", "Tidy"), Chore("b", "Tidy") };

        Assert.Equal(["a"], ChoreTicks.Match(chores, Monday, "sam", HouseholdAway.None, ["Tidy"]));
        Assert.Equal(["a", "b"], ChoreTicks.Match(chores, Monday, "sam", HouseholdAway.None, ["Tidy", "Tidy"]));
    }

    [Fact]
    public void ATitleNothingMatchesIsLeftOut()
    {
        Assert.Empty(ChoreTicks.Match([Chore("a", "Wipe counters")], Monday, "sam", HouseholdAway.None, ["Something else"]));
    }
}
