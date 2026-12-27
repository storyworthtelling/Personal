using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class BookMakerTests
{
    private const string Harbor = "The harbor had been frozen since the first week of the year and nobody on the front could say when it would open again, though the chandler had his own ideas.";
    private const string Boats = "Mara counted the boats from the window of the net loft, eleven of them, and wrote the number down in the book where her father had always written it.";
    private const string Ropes = "In the rope sheds the men sat round the stove and told each other the winters they remembered, each one colder than the one the last man had told.";

    private static string Said(BookChapter chapter, BookBlock block) => string.Concat(block.Pieces.Select(piece => piece.Kind switch
    {
        PieceOfText.Words => piece.Value,
        PieceOfText.LineEnd => "/",
        PieceOfText.Note => $"[{chapter.Notes.Single(note => note.Id == piece.Value).Mark}]",
        _ => "",
    }));

    private static List<string> Said(BookChapter chapter) => chapter.Blocks.Select(block => Said(chapter, block)).ToList();

    // Enough plain pages either side for the running heads and the size of the text to show.
    private static List<ReadPage> Among(params Typesetter[] pages)
    {
        var plain = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0).Paragraph(Boats).Paragraph(Ropes).Paragraph(Harbor).Paragraph(Boats);
        return [.. pages.Select(page => page.Page()), plain.Folio(90).Page(), plain.Folio(91).Page()];
    }

    private static Typesetter Opening(int number, string title) => new Typesetter().Sink(120).Centered($"{number}", 30).Centered(title, 34, 20).Sink(40);

    [Fact]
    public void ParagraphsComeBackWholeWithTheirBrokenWordsJoined()
    {
        var book = BookMaker.Make(Among(Opening(1, "The Long Freeze").Paragraph(Harbor.Replace("chandler", "chand~ler"), 0).Paragraph(Boats).Paragraph(Ropes)));

        Assert.Equal([Harbor, Boats, Ropes], Said(book.Chapters[0]).Take(3));
        Assert.Equal(("1", "The Long Freeze"), (book.Chapters[0].Number, book.Chapters[0].Title));
        Assert.Empty(book.Doubts);
    }

    [Fact]
    public void ASentenceGoesOnOverThePageAndPastTheRunningHead()
    {
        var words = Harbor.Split(' ');
        var first = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Boats, 0).Line(string.Join(' ', words.Take(11)));
        var second = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(string.Join(' ', words.Skip(11)), 0).Paragraph(Ropes);

        var book = BookMaker.Make(Among(first, second));

        Assert.Equal([Boats, Harbor, Ropes], Said(book.Chapters[0]).Take(3));
    }

    [Fact]
    public void ShortTalkStaysInParagraphsOfItsOwn()
    {
        var book = BookMaker.Make(Among(new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0)
            .Paragraph("“Eleven,” she said.").Paragraph("“There were twelve.”").Paragraph("“There were never twelve.”").Paragraph(Ropes)));

        Assert.Equal([Harbor, "“Eleven,” she said.", "“There were twelve.”", "“There were never twelve.”", Ropes], Said(book.Chapters[0]).Take(5));
        Assert.All(book.Chapters[0].Blocks, block => Assert.Equal(BlockKind.Paragraph, block.Kind));
    }

    [Fact]
    public void APoemKeepsItsLinesAndAQuotationItsPlace()
    {
        var page = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0)
            .Line("The ice came down the river,", 100, above: 20).Line("the river came to town", 100).Line("and every boat along the front", 100).Line("was locked and folded down", 100)
            .Sink(20).Paragraph(Boats, 0).Sink(20).Paragraph(Ropes, 0, inset: 60).Sink(20).Paragraph(Harbor, 0);

        var blocks = BookMaker.Make(Among(page)).Chapters[0].Blocks;

        Assert.Equal([BlockKind.Paragraph, BlockKind.Poem, BlockKind.Paragraph, BlockKind.Quotation, BlockKind.Paragraph], blocks.Take(5).Select(block => block.Kind));
        Assert.Equal("The ice came down the river,\nthe river came to town\nand every boat along the front\nwas locked and folded down", blocks[1].Text);
        Assert.Equal(Ropes, blocks[3].Text);
    }

    [Fact]
    public void FootnotesAreTiedToTheirPlaceAndLeaveTheText()
    {
        var page = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats.Replace("loft,", "loft,^2^"))
            .Foot("^1^ The log of the harbor master gives the third of January.", "^2^ The loft burned down in the spring and was not built again.");

        var chapter = BookMaker.Make(Among(page)).Chapters[0];

        Assert.Equal(Harbor.Replace("year", "year[1]"), Said(chapter)[0]);
        Assert.Equal(Boats.Replace("loft,", "loft,[2]"), Said(chapter)[1]);
        Assert.Equal(["The log of the harbor master gives the third of January.", "The loft burned down in the spring and was not built again."], chapter.Notes.Select(note => note.Text));
    }

    [Fact]
    public void AMarkNobodyCouldReadIsSettledByItsPlaceAmongTheOthers()
    {
        var page = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("year", "year^1^").Replace("again,", "again,^’^"), 0).Paragraph(Boats.Replace("loft,", "loft,^3^"))
            .Foot("^1^ The log of the harbor master gives the third of January.", "^°^ Sam Reed said in April, and was laughed at.", "^3^ The loft burned down in the spring.");

        var book = BookMaker.Make(Among(page));

        Assert.Equal(Harbor.Replace("year", "year[1]").Replace("again,", "again,[2]"), Said(book.Chapters[0])[0]);
        Assert.Empty(book.Doubts);
    }

    [Fact]
    public void AMarkThatOpensAParagraphIsTheQuotationMarkLeftOut()
    {
        var page = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph("^’^Eleven,” she said.").Paragraph(Boats)
            .Foot("^1^ The log of the harbor master gives the third of January.");

        var book = BookMaker.Make(Among(page));

        Assert.Equal("“Eleven,” she said.", Said(book.Chapters[0])[1]);
        Assert.Empty(book.Doubts);
    }

    [Fact]
    public void ANoteCarriedToTheNextPageStillFindsItsMark()
    {
        var first = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats.Replace("written it.", "written it.^2^"))
            .Foot("^1^ The log of the harbor master gives the third of January.");
        var second = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Ropes.Replace("stove", "stove^3^"))
            .Foot("^2^ The book is lost.", "^3^ The stove came off a ship.");

        var book = BookMaker.Make(Among(first, second));

        Assert.Equal(Boats.Replace("written it.", "written it.[2]"), Said(book.Chapters[0])[1]);
        Assert.Equal(["1", "2", "3"], book.Chapters[0].Notes.Select(note => note.Mark));
        Assert.Empty(book.Doubts);
    }

    [Fact]
    public void ANoteThatCouldBelongInTwoPlacesIsLeftForSomeoneToSettle()
    {
        // Two marks nobody could read and one note: either could be its place.
        var page = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("year", "year^’^").Replace("again,", "again,^’^"), 0)
            .Foot("^1^ The log of the harbor master gives the third of January.");

        var book = BookMaker.Make(Among(page));

        Assert.Contains(book.Doubts, doubt => doubt is { Kind: DoubtKind.NoteWithoutPlace, Page: 0 });
        Assert.Equal(2, book.Doubts.Count(doubt => doubt.Kind == DoubtKind.PlaceWithoutNote));
        // Its words aren't lost meanwhile: they wait at the back.
        Assert.Contains("log of the harbor master", string.Join(' ', Said(book.Chapters[^1])));
    }

    [Fact]
    public void EndnotesGoBackToTheChapterTheirHeadingNames()
    {
        var one = Opening(1, "The Long Freeze").Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats);
        var two = Opening(2, "Counting the Boats").Paragraph(Ropes.Replace("stove", "stove^1^"), 0).Paragraph(Harbor);
        var notes = new Typesetter().Sink(120).Centered("Notes", 34).Sink(30)
            .Line("The Long Freeze", 0, 16).Paragraph("1. The log of the harbor master gives the third of January.", 0, 15.6)
            .Line("Counting the Boats", 0, 16, 10).Paragraph("1. The stove came off a ship.", 0, 15.6);
        var plain = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0).Paragraph(Boats).Paragraph(Ropes).Paragraph(Harbor);

        var book = BookMaker.Make([one.Page(), plain.Page(), two.Page(), plain.Page(), notes.Page()]);

        Assert.Equal(["The Long Freeze", "Counting the Boats"], book.Chapters.Select(chapter => chapter.Title));
        Assert.Equal("The log of the harbor master gives the third of January.", Assert.Single(book.Chapters[0].Notes).Text);
        Assert.Equal("The stove came off a ship.", Assert.Single(book.Chapters[1].Notes).Text);
    }

    [Theory]
    [InlineData("Six Weeks", "", "Six Weeks")]
    [InlineData("I Remember the Ice", "", "I Remember the Ice")]
    [InlineData("Chapter Six Weeks of Ice", "Chapter Six", "Weeks of Ice")]
    [InlineData("VII. The Thaw", "VII", "The Thaw")]
    [InlineData("12 The Thaw", "12", "The Thaw")]
    public void AChapterNumberIsTakenOnlyWhenItIsOne(string heading, string number, string title)
    {
        var book = BookMaker.Make(Among(new Typesetter().Sink(150).Centered(heading, 34).Sink(40).Paragraph(Harbor, 0).Paragraph(Boats)));

        Assert.Equal((number, title), (book.Chapters[0].Number, book.Chapters[0].Title));
    }

    [Fact]
    public void AWordThePhoneWasNotSureOfIsShownUnlessTheBookUsesItElsewhere()
    {
        var book = BookMaker.Make(Among(new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor.Replace("ideas", "¿idcas").Replace("harbor", "¿harbor"), 0).Paragraph(Boats)));

        var doubt = Assert.Single(book.Doubts);
        Assert.Equal((DoubtKind.Word, "idcas.", 0), (doubt.Kind, doubt.Subject, doubt.Page));
    }

    [Fact]
    public void APictureWaitsForTheSentenceItInterruptsToEnd()
    {
        var words = Harbor.Split(' ');
        var first = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Boats, 0).Line(string.Join(' ', words.Take(11)));
        var second = new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Picture(300).Paragraph(string.Join(' ', words.Skip(11)), 0).Paragraph(Ropes);

        var blocks = BookMaker.Make(Among(first, second)).Chapters[0].Blocks;

        Assert.Equal([BlockKind.Paragraph, BlockKind.Paragraph, BlockKind.Picture, BlockKind.Paragraph], blocks.Take(4).Select(block => block.Kind));
        Assert.Equal(Harbor, blocks[1].Text);
        Assert.Equal(1, blocks[2].Page);
    }

    [Fact]
    public void ABookPhotographedAtASlantReadsTheSame()
    {
        Typesetter Slanted() => new() { Slant = 0.02 };
        var pages = new[] { Slanted().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0).Paragraph(Boats).Paragraph("“Eleven,” she said.").Paragraph(Ropes).Paragraph(Harbor) };

        Assert.Equal([Harbor, Boats, "“Eleven,” she said.", Ropes, Harbor], Said(BookMaker.Make(Among(pages)).Chapters[0]).Take(5));
    }

    [Fact]
    public void ABlankPageIsAsked()
    {
        var pages = Among(new Typesetter().Head("THE HARBOR WINTER", "MARA LIND").Paragraph(Harbor, 0).Paragraph(Boats), new Typesetter());

        Assert.Contains(BookMaker.Make(pages).Doubts, doubt => doubt is { Kind: DoubtKind.Blank, Page: 1 });
    }
}
