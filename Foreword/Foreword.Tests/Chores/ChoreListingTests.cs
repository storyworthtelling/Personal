using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreListingTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly IReadOnlyDictionary<string, string> Names = new Dictionary<string, string> { ["sam"] = "Sam", ["lee"] = "Lee" };

    private static SharedChore Chore(string id, int minutes = 10, string? assignee = null, string? parent = null, DateOnly? doneOn = null, DateOnly? due = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = TaskKind.Once, Minutes = minutes, Due = due },
        AssigneeId = assignee,
        ParentId = parent,
        DoneOn = doneOn,
    };

    [Fact]
    public void ALentChoreSaysWhoHasItAndSendingItEndsTheLoan()
    {
        var lent = SharedChores.StandIn(Chore("bins", assignee: "sam"), "lee", Monday);

        string For(SharedChore chore, string? me, DateOnly day) => ChoreListing.Rows([chore], Names, day, me)[0].For;

        Assert.Equal("Lee has it while you’re away", For(lent, "sam", Monday));
        Assert.Equal("For Lee while Sam is away", For(lent, "lee", Monday));
        Assert.Equal("For Sam", For(lent, "sam", Monday.AddDays(1)));
        Assert.Equal("For Lee", For(SharedChores.Assign(lent, "lee"), "sam", Monday));
    }

    [Fact]
    public void PiecesSitUnderTheirJobAndTheJobSaysWhatIsLeft()
    {
        var rows = ChoreListing.Rows([Chore("job", 60), Chore("a", 15, parent: "job"), Chore("b", 20, parent: "job", doneOn: Monday)], Names, Monday);

        Assert.Equal(["job", "a", "b"], rows.Select(r => r.Id));
        Assert.Equal([false, true, true], rows.Select(r => r.IsPiece));
        Assert.Equal("15 min", rows[0].Minutes);
    }

    [Fact]
    public void WhoItIsForIsTheNameOrSaysItIsNotPlannedYet()
    {
        var rows = ChoreListing.Rows([Chore("a", assignee: "lee"), Chore("b"), Chore("c", assignee: "gone")], Names, Monday);

        Assert.Equal(["For Lee", "Not planned yet", "Not planned yet"], rows.Select(r => r.For));
    }

    [Fact]
    public void DoneChoresGoToTheFootAndSayDone()
    {
        var rows = ChoreListing.Rows([Chore("done", doneOn: Monday), Chore("open")], Names, Monday);

        Assert.Equal(["open", "done"], rows.Select(r => r.Id));
        Assert.Equal("Done", rows[1].For);
    }

    [Fact]
    public void OldestDueComesFirst()
    {
        var rows = ChoreListing.Rows([Chore("late", due: Monday), Chore("early", due: Monday.AddDays(-3))], Names, Monday);

        Assert.Equal(["early", "late"], rows.Select(r => r.Id));
    }

    [Fact]
    public void APieceWhoseJobIsGoneStillShows()
    {
        var rows = ChoreListing.Rows([Chore("orphan", parent: "missing")], Names, Monday);

        Assert.Equal(["orphan"], rows.Select(r => r.Id));
    }
}

public class ChoreMakingTests
{
    [Fact]
    public void ARoadWordedTaskBecomesAnOpenChore()
    {
        var chore = ChoreMaking.From(new ForewordTask { Id = "x", Title = "Sweep", Kind = TaskKind.Once, Minutes = 10 });

        Assert.Equal("x", chore.Id);
        Assert.Null(chore.AssigneeId);
        Assert.Null(chore.ParentId);
    }

    [Fact]
    public void APieceIsAnOnceChoreUnderItsJobWithItsOwnMinutes()
    {
        var job = ChoreMaking.From(new ForewordTask { Id = "job", Title = "Garage", Kind = TaskKind.Once, Minutes = 60 });

        var piece = ChoreMaking.Piece(job, "Sort the shelves", 20, "piece1");

        Assert.Equal("job", piece.ParentId);
        Assert.Equal(20, piece.Task.Minutes);
        Assert.Equal(TaskKind.Once, piece.Task.Kind);
        Assert.Equal("piece1", piece.Id);
    }

    [Fact]
    public void APieceOfAPieceJoinsItsSiblingsUnderTheTopJob()
    {
        var job = ChoreMaking.From(new ForewordTask { Id = "job", Title = "Garage", Kind = TaskKind.Once });
        var piece = ChoreMaking.Piece(job, "Shelves", 20, "p1");

        var deeper = ChoreMaking.Piece(piece, "Top shelf", 5, "p2");

        Assert.Equal("job", deeper.ParentId);
    }
}

public class ChoreCapStepsTests
{
    [Theory]
    [InlineData(30, true, 45)]
    [InlineData(30, false, 15)]
    [InlineData(0, false, 0)]
    [InlineData(480, true, 480)]
    [InlineData(10, true, 15)]
    [InlineData(10, false, 0)]
    public void StepsGoByAQuarterHourAndStayInRange(int from, bool up, int to) =>
        Assert.Equal(to, ChoreCapSteps.Next(from, up));
}
