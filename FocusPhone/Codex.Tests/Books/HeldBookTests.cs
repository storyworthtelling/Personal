using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>A book's pages as they come in (approved boards, Dec 2026). Every book here is invented.</summary>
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
    public void AMissingPageGoesIntoItsGap()
    {
        var book = Book(84, 85, 86, 87, 90, 91);

        Assert.Equal([88, 89], book.Count.Missing);
        Assert.Equal(("Pages 88 and 89 are missing.", "Scan them and Plate puts them in their place."), BookWords.Troubles(book)[0]);
        Assert.Equal("Scan 88 and 89", BookWords.ScanMissing(book));
        Assert.Equal([PageCellKind.Missing, PageCellKind.Missing], PageGrid.Of(book).Skip(4).Take(2).Select(cell => cell.Kind));

        var filled = book.With(Page(88)).With(Page(89));
        Assert.Equal([84, 85, 86, 87, 88, 89, 90, 91], filled.Count.Numbers.OfType<int>());
        Assert.Empty(BookWords.Troubles(filled));
        Assert.Null(filled.AfterFirstGap);
    }

    [Fact]
    public void AMissingPageWhoseNumberCannotBeReadStillGoesIntoTheGap()
    {
        var book = Book(84, 85, 86, 87, 90, 91);

        var filled = book.With(new HeldPage("plate", Now, [], 0.5), new PageScan("plate", Before: book.AfterFirstGap));

        Assert.Equal("plate", filled.Pages[4].Id);
        Assert.Equal("more", book.With(new HeldPage("more", Now, [], 0.5)).Pages[^1].Id);
    }

    [Fact]
    public void ABlurredPageIsJudgedAgainstTheRestOfItsBookAndScannedAgain()
    {
        var book = new HeldBook("b1", Now, Card, [Page(93), Page(94), Page(95), Page(96, 0.2), Page(97), new HeldPage("map", Now, [98], 0)]);

        Assert.Equal(("Page 96 is blurred.", BookWords.HoldAPage), Assert.Single(BookWords.Troubles(book)));
        Assert.Equal(PageCellKind.Blurred, PageGrid.Of(book)[3].Kind);

        var mended = book.With(Page(96, 0.55), new PageScan("p96-0.55", Over: "p96-0.2"));
        Assert.Equal(6, mended.Pages.Count);
        Assert.Empty(BookWords.Troubles(mended));
    }

    [Fact]
    public void PrintTooSmallToReadIsSaidAndTheFaultIsOnThePage()
    {
        var book = new HeldBook("b1", Now, Card, [Page(1), Page(2) with { Small = true }, Page(3)]);

        Assert.Equal("The print on page 2 is too small to read well.", Assert.Single(BookWords.Troubles(book)).Headline);
        Assert.Equal(PageCellKind.Small, PageGrid.Of(book)[1].Kind);
    }

    [Fact]
    public void APageReadAgainAfterARestartIsNotHeldTwice()
    {
        var book = Book(84, 85);

        Assert.Same(book, book.With(book.Pages[1]));
    }

    [Fact]
    public void AWaitingPageKeepsItsPlaceInItsFileName()
    {
        var run = PageScan.Run(Now, 12, over: "20261227190000000-004");

        Assert.Equal(run, run.Select(page => PageScan.Read(page.FileName)));
        Assert.Equal(run.Select(page => page.FileName), run.Select(page => page.FileName).Order(StringComparer.Ordinal));
        Assert.Null(run[1].Over);
        var gap = PageScan.Run(Now, 2, before: "scan-0090");
        Assert.All(gap, page => Assert.Equal("scan-0090", PageScan.Read(page.FileName).Before));
    }

    [Fact]
    public void AFinishedScanSaysHowFarItsReadingHasCome()
    {
        var scan = new DriveScan("f1", "Harbour.pdf");

        Assert.Equal("Bringing the scan from Drive…", BookWords.Reading(scan));
        Assert.Equal("Bringing the scan from Drive: 80.0 MB of 204.2 MB", BookWords.Reading(scan, (83_886_080, 214_137_544, false)));
        Assert.Equal("The connection dropped at 80.0 MB of 204.2 MB. Trying again…", BookWords.Reading(scan, (83_886_080, 214_137_544, true)));
        Assert.Equal("Waiting for a connection to Drive…", BookWords.Reading(scan, (0, 0, true)));
        Assert.Equal("Reading page 143 of 318", BookWords.Reading(scan with { Pages = 318, Done = 142 }));
        Assert.False(scan.Finished);
        Assert.True((scan with { Pages = 318, Done = 318 }).Finished);
    }

    [Fact]
    public void TheFirstPagesAreToldApart()
    {
        static ReadPage Of(params string[] lines) => new(900, 1300, lines.Select((text, at) => new ReadLine(
            [.. text.Split(' ').Select((word, i) => new ReadWord(word, new Box(i * 60, at * 30, i * 60 + 50, at * 30 + 20)))], 20, at * 30 + 20)).ToList(), []);
        var prose = Of([.. Enumerable.Repeat("the boats stood upright in the bay all that winter", 30)]);

        Assert.True(BookFront.IsCover(Of("THE HARBOUR WINTER")));
        Assert.True(BookFront.IsCover(prose with { Pictures = [new Box(0, 0, 900, 700)] }));
        Assert.False(BookFront.IsCover(prose));
        Assert.Equal(1, BookFront.TitlePage([Of("The Harbour", "Winter"), Of("THE HARBOUR WINTER", "Mara Lind", "Saltmarsh Press"), prose], "The Harbour Winter"));
        Assert.Equal(-1, BookFront.TitlePage([prose], "The Harbour Winter"));
    }

    [Fact]
    public void APagePutBackKeepsWhatWasTakenMeanwhile()
    {
        var book = Book(84, 85, 86);
        var removed = book.Pages[1];

        var later = book.Without(removed.Id).With(Page(87)).With(Page(88)).PutBack(removed, 1);

        Assert.Equal([84, 85, 86, 87, 88], later.Count.Numbers);
        Assert.Same(later, later.PutBack(removed, 1));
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
        Assert.Equal("Next is page 1404.", BookWords.Next(Book(1402, 1403)));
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
        var book = Book(84, 85, 87) with { Scan = new DriveScan("f1", "Harbour.pdf", 318, 142) };
        var back = HeldBookCodec.Read(HeldBookCodec.Write(book))!;
        Assert.Equal(book.Card, back.Card);
        Assert.Equal(book.Scan, back.Scan);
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
