using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>Taking a book's pages (approved boards 1 to 5). Every book here is invented.</summary>
public class HeldBookTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 19, 0, 0);
    private static readonly BookCard Card = new("The Harbour Winter", "Mara Lind", "Historical fiction", "The Saltmarsh Books", true, 2, 312);

    private static HeldPage Page(int number, double crisp = 0.5) => new($"p{number}-{crisp}", Now, [number], crisp);

    private static HeldBook Book(params int[] numbers) => new("b1", Now, Card, numbers.Select(number => Page(number)).ToList());

    [Fact]
    public void AStartedBookSaysHowFarItHasCome()
    {
        var book = Book([.. Enumerable.Range(1, 214)]);

        Assert.Equal("214 of 312 pages", BookWords.Progress(book));
        Assert.Equal("Carry on from page 215", BookWords.CarryOn(book));
        Assert.False(book.Whole);
        Assert.Equal("214 pages", BookWords.Progress(book with { Card = Card with { LastPage = null } }));
        Assert.Equal("0 pages", BookWords.Progress(Book()));
    }

    [Fact]
    public void LeavesTurnedTogetherAreMissedAndGoBackWhereTheyBelong()
    {
        var book = Book(84, 85, 86, 87, 90, 91);

        Assert.Equal([88, 89], book.Count.Missing);
        Assert.Equal(("Pages 88 and 89 are missing.", "Two leaves probably turned together."), BookWords.Troubles(book)[0]);
        Assert.Equal("Take 88 and 89", BookWords.TakeMissing(book));
        Assert.Equal("Turn to pages 88 and 89. Plate puts them where they belong.", BookWords.Wanted(book));
        Assert.Equal([PageCellKind.Missing, PageCellKind.Missing], PageGrid.Of(book).Skip(4).Take(2).Select(cell => cell.Kind));

        var filled = book.With([Page(88), Page(89)]);
        Assert.Equal([84, 85, 86, 87, 88, 89, 90, 91], filled.Count.Numbers.OfType<int>());
        Assert.Empty(BookWords.Troubles(filled));
    }

    [Fact]
    public void AGapFilledByASpreadDoesNotTakeTheOtherPageTwice()
    {
        var filled = Book(84, 85, 86, 88, 89, 90).With([Page(86, 0.4), Page(87)]);

        Assert.Equal([84, 85, 86, 87, 88, 89, 90], filled.Count.Numbers.OfType<int>());
        Assert.Empty(filled.Count.Repeated);
    }

    [Fact]
    public void APagePutBackKeepsWhatWasTakenMeanwhile()
    {
        var book = Book(84, 85, 86);
        var removed = book.Pages[1];

        var later = book.Without(removed.Id).With([Page(87), Page(88)]).PutBack(removed, 1);

        Assert.Equal([84, 85, 86, 87, 88], later.Count.Numbers);
        Assert.Same(later, later.PutBack(removed, 1));
    }

    [Fact]
    public void AHandPassingOverTheBookDoesNotTakeTheSameSpreadTwice()
    {
        var book = Book(84, 85, 86, 87);

        Assert.Same(book, book.With([Page(86, 0.4), Page(87, 0.4)]));
        Assert.Same(book, book.With([new HeldPage("unread", Now, [], 0.5), Page(87, 0.4)]));
        Assert.Same(book, book.With([Page(84, 0.4), Page(85, 0.4)]));
        // A verse 12 or an unread number is no reason to drop a page.
        Assert.Equal(6, book.With([new HeldPage("a", Now, [84], 0.5), new HeldPage("b", Now, [], 0.5)]).Pages.Count);
        Assert.Equal(6, book.With([new HeldPage("a", Now, [86, 88], 0.5), Page(89)]).Pages.Count);
        Assert.Equal(6, book.With([new HeldPage("a", Now, [], 0.5), new HeldPage("b", Now, [], 0.5)]).Pages.Count);
    }

    [Fact]
    public void ABlurredPageIsJudgedAgainstTheRestOfItsBookAndTakenAgain()
    {
        var book = new HeldBook("b1", Now, Card, [Page(93), Page(94), Page(95), Page(96, 0.2), Page(97), new HeldPage("map", Now, [98], 0)]);

        Assert.Equal(("Page 96 is blurred.", BookWords.HoldAPage), Assert.Single(BookWords.Troubles(book)));
        Assert.Equal(PageCellKind.Blurred, PageGrid.Of(book)[3].Kind);

        var retaking = book with { Retaking = "p96-0.2" };
        Assert.Equal("Take page 96 again.", BookWords.Wanted(retaking));
        var mended = retaking.With([Page(96, 0.55), Page(97, 0.51)]);
        Assert.Equal(6, mended.Pages.Count);
        Assert.Null(mended.Retaking);
        Assert.Empty(BookWords.Troubles(mended));
    }

    [Fact]
    public void ABookIsWholeOnceItsLastPageIsInAndNothingIsMissing()
    {
        var book = Book([.. Enumerable.Range(1, 312)]);

        Assert.True(book.Whole);
        Assert.Equal("Every page is here", BookWords.CarryOn(book));
        Assert.False(book.Without("p100-0.5").Whole);
        Assert.False((book with { Card = Card with { LastPage = null } }).Whole);
    }

    [Fact]
    public void PageNumbersAreSetAsTheBookPrintsThem()
    {
        Assert.Equal("Taken · 1402 and 1403", BookWords.Taken([1402, 1403]));
        Assert.Equal("Taken · 7", BookWords.Taken([null, 7]));
        Assert.Equal("Taken · 2 pages", BookWords.Taken([null, null]));
        Assert.Equal("Carry on from page 1404", BookWords.CarryOn(Book(1402, 1403) with { Card = Card with { LastPage = 1900 } }));
    }

    [Fact]
    public void ANumberTuckedByTheSpineIsSeenThoughItStandsOffItsHeading()
    {
        static ReadLine Line(double left, double foot, params string[] words) =>
            new([.. words.Select((word, i) => new ReadWord(word, new Box(left + i * 60, foot - 20, left + i * 60 + 50, foot)))], 20, foot);
        var body = Enumerable.Range(0, 40).Select(row => Line(100, 200 + row * 30, "the", "boats", "stood", "upright", "in", "the", "bay"));

        Assert.Equal(518, PageLabeller.NumbersSeen(new ReadPage(900, 1500, [Line(100, 100, "HARBOR", "17:22"), Line(820, 130, "518"), .. body]))[0]);
    }

    [Fact]
    public void TheShelfIsTheSeriesWhenSeveralAuthorsShareItAndOtherwiseTheAuthor()
    {
        Assert.Equal("The Saltmarsh Books, a series", BookWords.Shelf(Card));
        Assert.Equal("Lind, Mara", BookWords.Shelf(Card with { SharedSeries = false }));
        Assert.Equal("Ivo Brandt and Mara Lind", BookWords.Filed("Ivo Brandt and Mara Lind"));
        Assert.Equal(BookWords.Unknown, BookWords.Shelf(BookCard.Empty));
    }

    [Fact]
    public void ABookAndItsPagesReadBackAsTheyWere()
    {
        var book = Book(84, 85, 87) with { Retaking = "p85-0.5" };
        var back = HeldBookCodec.Read(HeldBookCodec.Write(book))!;
        Assert.Equal(book.Card, back.Card);
        Assert.Equal(book.Retaking, back.Retaking);
        Assert.Equal(book.Count.Missing, back.Count.Missing);

        var page = new ReadPage(900, 1300, [new ReadLine([new ReadWord("harbor", new Box(1, 2, 3, 4), "7", "a", 0.8)], 20, 40, 60, true)], [new Box(5, 6, 7, 8)]) { Rules = [new PageRule(10, 700, 890, 704.5)] };
        var read = HeldBookCodec.ReadPage(HeldBookCodec.WritePage(page))!;
        Assert.Equal(page.Lines[0].Words[0], read.Lines[0].Words[0]);
        Assert.Equal((20, 40, 60, true), (read.Lines[0].Size, read.Lines[0].Foot, read.Lines[0].CapitalFoot, read.Lines[0].SizeGuessed));
        Assert.Equal(page.Pictures, read.Pictures);
        Assert.Equal(page.Rules, read.Rules);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"Id":"b1","Pages":[{}],"Card":{"Title":"x"}}""")]
    [InlineData("""{"Width":1,"Lines":[{"Words":[["a"]],"Boxes":[[1]]}]}""")]
    public void WhatDoesNotReadIsNoBookAndNoPage(string? text)
    {
        Assert.Null(HeldBookCodec.Read(text));
        Assert.Null(HeldBookCodec.ReadPage(text));
    }

    [Fact]
    public void TheCardComesFromTheReplyAndNothingIsMadeUp()
    {
        var card = BookCardReply.Read("""Here: {"title":"The Harbour Winter","author":"Mara Lind","genre":"Historical fiction","series":"The Saltmarsh Books","seriesHasSeveralAuthors":true,"volume":2}""")!;
        Assert.Equal(Card with { LastPage = null }, card);
        Assert.Null(BookCardReply.Read("""{"title":"","author":""}"""));
        Assert.Null(BookCardReply.Read("I can't tell."));
        Assert.Null(BookCardReply.Read("""{"title":"A","volume":"two"}""")!.Volume);
    }
}
