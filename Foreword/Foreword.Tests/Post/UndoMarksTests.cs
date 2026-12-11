using Foreword.Domain.Post;
using Xunit;

namespace Foreword.Tests.Post;

public class UndoMarksTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 20, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheNumbersMarkedBecomeTheChangesToUndo()
    {
        var shown = new ShownPostLines(new DateOnly(2026, 12, 12), ["a", "b", "c"]);

        Assert.Equal(["a", "c"], UndoMarks.Parse("""{"marked":[1,3]}""", shown));
    }

    [Fact]
    public void ANumberThatWasNeverPrintedOrRepeatedOrNotANumberIsIgnored()
    {
        var shown = new ShownPostLines(new DateOnly(2026, 12, 12), ["a", "b"]);

        Assert.Equal(["b"], UndoMarks.Parse("""Here: {"marked":[2,2,9,0,"x"]}""", shown));
    }

    [Fact]
    public void AReplyThatIsNotTheShapeAsksForNothing()
    {
        var shown = new ShownPostLines(new DateOnly(2026, 12, 12), ["a"]);

        Assert.Empty(UndoMarks.Parse("no idea", shown));
        Assert.Empty(UndoMarks.Parse("""{"marked":"all"}""", shown));
        Assert.Empty(UndoMarks.Parse("", shown));
    }

    [Fact]
    public void ThePageShownIsKeptUntilItIsReadBackThenForgotten()
    {
        var book = PostAddedBook.Empty.Accept([new PostAddedLine("a", "Added: x"), new PostAddedLine("b", "Added: y")], Now)
            .Shown(new DateOnly(2026, 12, 12), ["a", "b"]);

        Assert.Equal(["a", "b"], book.ShownOn(new DateOnly(2026, 12, 12))!.Ids);
        Assert.Null(book.ShownOn(new DateOnly(2026, 12, 13)));
        Assert.Null(book.ReadBack().ShownOn(new DateOnly(2026, 12, 12)));
    }

    [Fact]
    public void OnlyPostsLinesCanBeUndone()
    {
        var lines = new[]
        {
            new PostAddedLine("a", "Added: x"),
            new PostAddedLine("i", "Balance updated: Car loan, was $1.00, now $2.00", PostAddedSources.Index),
        };

        Assert.Equal(["a"], UndoMarks.Undoable(lines).Select(line => line.Id));
    }
}
