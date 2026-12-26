using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreLinesTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static SharedChore Chore(string id, int minutes, string? assignee, string? parent = null, DateOnly? doneOn = null, DateOnly? due = null, TaskKind kind = TaskKind.Once) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = kind, Minutes = minutes, Due = due },
        AssigneeId = assignee,
        ParentId = parent,
        DoneOn = doneOn,
    };

    [Fact]
    public void APersonsPageHoldsWhatIsAssignedToThemAndOpen()
    {
        var chores = new[] { Chore("mine", 10, "sam"), Chore("hers", 10, "lee"), Chore("nobodys", 10, null), Chore("done", 10, "sam", doneOn: Monday) };

        var lines = ChoreLines.For(chores, Monday, "sam", HouseholdAway.None);

        Assert.Equal(["Chore mine"], lines.Select(l => l.Task.Title));
    }

    [Fact]
    public void AnUnfinishedChoreFromBeforeStillPrints()
    {
        var older = Chore("old", 10, "sam", due: Monday.AddDays(-9));

        Assert.Single(ChoreLines.For([older], Monday, "sam", HouseholdAway.None));
    }

    [Fact]
    public void EachLineSaysItsMinutes()
    {
        var line = Assert.Single(ChoreLines.For([Chore("a", 20, "sam")], Monday, "sam", HouseholdAway.None));

        Assert.Equal("20 min", line.Note);
    }

    [Fact]
    public void APieceNamesTheJobItBelongsToAndTheJobItselfDoesNotPrint()
    {
        var chores = new[] { Chore("garage", 90, null), Chore("boxes", 15, "sam", parent: "garage") };

        var line = Assert.Single(ChoreLines.For(chores, Monday, "sam", HouseholdAway.None));

        Assert.Equal("Chore boxes", line.Task.Title);
        Assert.Equal("15 min · part of Chore garage", line.Note);
    }

    [Fact]
    public void ARepeatingChoreIsOneLineAndLeavesOnceDoneToday()
    {
        var bins = Chore("bins", 5, "sam", kind: TaskKind.Rule);

        Assert.Single(ChoreLines.For([bins], Monday, "sam", HouseholdAway.None));
        Assert.Empty(ChoreLines.For([SharedChores.Complete(bins, Monday)], Monday, "sam", HouseholdAway.None));
    }

    [Fact]
    public void TheOldestComesFirst()
    {
        var chores = new[] { Chore("b", 10, "sam", due: Monday), Chore("a", 10, "sam", due: Monday.AddDays(-3)) };

        Assert.Equal(["Chore a", "Chore b"], ChoreLines.For(chores, Monday, "sam", HouseholdAway.None).Select(l => l.Task.Title));
    }
}
