using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Xunit;

namespace Foreword.Tests.Reading;

public class OwnReadingTests
{
    private static readonly DateOnly Day = new(2027, 1, 4);

    private static int Book(string name) => BibleCanon.Books.ToList().FindIndex(book => book.Name == name);

    private static StudyBook Study(string author, CommentaryKind kind, int? written = null) => new(author, "Ruth", author, kind, [7], written);

    [Fact]
    public void ThePlaceGoesStraightThroughTheBible()
    {
        Assert.Equal("Ruth 4, day two", new ReadingPlace(7, 4, 2).Line);
        Assert.Equal(new ReadingPlace(8, 1), new ReadingPlace(7, 4, 2).NextChapter());
        Assert.Equal(new ReadingPlace(7, 3), new ReadingPlace(7, 2).NextChapter());
        Assert.Equal(new ReadingPlace(0, 1), new ReadingPlace(Book("Revelation"), 22).NextChapter());
        Assert.Equal("Psalm 23, day one", new ReadingPlace(Book("Psalms"), 23).Line);
    }

    [Fact]
    public void ACheckedBoxMovesThePlaceOneStepOnce()
    {
        var place = new ReadingPlace(7, 2);
        var state = new OwnReadingState(place) { Printed = new PrintedPlace(Day, place, place with { Day = 2 }) };

        var after = state.Checked(Day);
        Assert.Equal(place with { Day = 2 }, after.Place);
        Assert.Equal(after, after.Checked(Day));
        // Another day's page, or a place the owner has changed since, moves nothing.
        Assert.Equal(place, state.Checked(Day.AddDays(1)).Place);
        Assert.Equal(new ReadingPlace(0, 1), (state with { Place = new ReadingPlace(0, 1) }).Checked(Day).Place);
    }

    [Fact]
    public void WhatIsKeptReadsBackAndNonsenseIsNoReading()
    {
        var state = new OwnReadingState(new ReadingPlace(7, 2, 2)).Move(7, "m", 2).Move(7, "m", 1).Name("x", [7, 8]);
        var read = OwnReadingState.Read(state.Write());

        Assert.Equal(state.Place, read.Place);
        Assert.Equal([new MovedBook(7, "m", 1)], read.Moved);
        Assert.Equal([7, 8], Assert.Single(read.Named).Books);
        Assert.Null(OwnReadingState.Read("{").Place);
        Assert.Null(OwnReadingState.Read("{\"Place\":{\"Book\":90,\"Chapter\":1,\"Day\":1}}").Place);
        Assert.Null((state with { Off = true }).Reading);
    }

    [Fact]
    public void EachDayHasItsOwnBooksInTheOwnersOrder()
    {
        SharedBook[] books =
        [
            new(Study("Lena Newer", CommentaryKind.Tyndale, 2018), 14), new(Study("Orin Older", CommentaryKind.Tyndale, 1958), 13),
            new(Study("W", CommentaryKind.Wright), 9), new(Study("M", CommentaryKind.McKnight), 9),
        ];
        var days = TwoDays.Share(books, 5, _ => null);

        Assert.Equal(["M", "Orin Older"], days.One.Select(book => book.Book.Author));
        Assert.Equal(["W", "Lena Newer"], days.Two.Select(book => book.Book.Author));
    }

    [Fact]
    public void OneTyndaleOrThreeGoWhereTheDaysComeOutClosest()
    {
        var (w, m) = (new SharedBook(Study("W", CommentaryKind.Wright), 9), new SharedBook(Study("M", CommentaryKind.McKnight), 9));
        var one = TwoDays.Share([w, m, new(Study("A", CommentaryKind.Tyndale), 6)], 5, _ => null);
        Assert.Equal(["W", "A"], one.Two.Select(book => book.Book.Author));

        var three = TwoDays.Share([w, m, new(Study("C", CommentaryKind.Tyndale, 2010), 5), new(Study("A", CommentaryKind.Tyndale, 1950), 8), new(Study("B", CommentaryKind.Tyndale, 1980), 5)], 5, _ => null);
        Assert.Equal(["M", "A"], three.One.Select(book => book.Book.Author));
        Assert.Equal(["W", "B", "C"], three.Two.Select(book => book.Book.Author));
    }

    [Fact]
    public void AMovedBookStaysWhereItWasPut()
    {
        var days = TwoDays.Share([new(Study("W", CommentaryKind.Wright), 9), new(Study("M", CommentaryKind.McKnight), 9)], 5, book => book.Author == "W" ? 1 : null);

        Assert.Equal(["M", "W"], days.One.Select(book => book.Book.Author).Order());
        Assert.Empty(days.Two);
    }

    [Fact]
    public void ABookIsCalledByItsKindOrItsAuthor()
    {
        Assert.Equal("Tyndale", Study("Orin Older", CommentaryKind.Tyndale).Label);
        Assert.Equal("Older on chapter 3", Study("Orin Older and Lena Newer", CommentaryKind.Tyndale).About(3));
        Assert.Equal("Older", Study("Orin Older", CommentaryKind.Other).Label);
        Assert.Equal("1 Cor 14", ShortNames.Of(new ReadingPlace(Book("1 Corinthians"), 14)));
        Assert.Equal("Jude", ShortNames.Of(new ReadingPlace(Book("Jude"), 1)));
        Assert.Equal("Ruth 2", ShortNames.Of(new ReadingPlace(7, 2)));
    }
}
