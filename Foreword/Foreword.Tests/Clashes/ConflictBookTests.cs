using Foreword.Domain.Calendar;
using Xunit;

namespace Foreword.Tests.Clashes;

/// <summary>What waits behind Today's fold: the check's conflicts less those let go with "Not a problem".</summary>
public class ConflictBookTests
{
    private static readonly DateOnly Day = new(2026, 12, 23);

    private static Conflict C(string key, int day = 0) =>
        new(ConflictKind.Overlap, Day.AddDays(day), Day.AddDays(day).ToDateTime(new TimeOnly(15, 0)), key, "Two things at once", "…");

    [Fact]
    public void ALetGoConflictIsNotShown()
    {
        var book = new ConflictBook([C("a"), C("b")], ["a"]);

        Assert.Equal(["b"], book.Waiting(Day).Select(conflict => conflict.Key));
    }

    [Fact]
    public void APastConflictIsNotShown()
    {
        var book = new ConflictBook([C("old", -1), C("today")], []);

        Assert.Equal(["today"], book.Waiting(Day).Select(conflict => conflict.Key));
    }

    [Fact]
    public void LettingGoIsKept()
    {
        var book = new ConflictBook([C("a")], []).LetGo("a");

        Assert.Empty(book.Waiting(Day));
        Assert.Contains("a", book.LetGoKeys);
    }

    [Fact]
    public void ANewCheckKeepsWhatWasLetGo()
    {
        var book = new ConflictBook([C("a")], ["a"]).WithFound([C("a"), C("c")]);

        Assert.Equal(["c"], book.Waiting(Day).Select(conflict => conflict.Key));
    }

    [Fact]
    public void OnlyTheNewestLettingsGoAreKept()
    {
        var book = new ConflictBook([], [.. Enumerable.Range(0, 300).Select(i => "k" + i)]).LetGo("last");

        Assert.Equal(ConflictBook.MaxLetGo, book.LetGoKeys.Count);
        Assert.Equal("last", book.LetGoKeys[^1]);
    }

    [Fact]
    public void TheBookRoundTrips()
    {
        var book = new ConflictBook([C("a")], ["b"]);

        var back = ConflictBook.Read(book.Write());

        Assert.Equal("a", Assert.Single(back.Found).Key);
        Assert.Equal(["b"], back.LetGoKeys);
    }

    [Fact]
    public void AnUnreadableBookIsEmpty()
    {
        Assert.Empty(ConflictBook.Read("{nope").Found);
    }
}
