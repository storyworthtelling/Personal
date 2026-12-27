using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>From what the phone couldn't settle, through what Claude says about it, to the book.</summary>
public sealed class BookDraftTests
{
    private const string Harbor = "The harbor had been frozen since the first week of the year and nobody on the front could say when it would open again, though the chandler had his own ideas.";
    private const string Boats = "Mara counted the boats from the window of the net loft, eleven of them, and wrote the number down in the book where her father had always written it.";
    private const string Ropes = "In the rope sheds the men sat round the stove and told each other the winters they remembered, each one colder than the one the last man had told.";

    private static Typesetter Headed() => new Typesetter().Head("THE HARBOR WINTER", "MARA LIND");

    private static List<ReadPage> Among(params Typesetter[] pages)
    {
        var plain = Headed().Paragraph(Harbor, 0).Paragraph(Boats).Paragraph(Ropes).Paragraph(Harbor).Paragraph(Boats);
        return [.. pages.Select(page => page.Page()), plain.Folio(90).Page(), plain.Folio(91).Page()];
    }

    private static BookDraft Draft(List<ReadPage> pages, BookMaking? making = null, BookMemory? memory = null) =>
        BookDraft.Of([.. pages.Select((_, i) => $"p{i}")], pages, making ?? BookMaking.Fresh, memory);

    // Asks about everything in doubt, with this one reply.
    private static BookDraft Answered(List<ReadPage> pages, string reply, bool last = true)
    {
        var draft = Draft(pages);
        var ask = Assert.Single(BookAsks.Of(draft.Doubts, draft.Pages));
        return Draft(pages, BookMaking.Fresh.With(BookAsks.Read(reply, ask, draft.Ids, draft.Pages, last)!));
    }

    private static string TextOf(BookDraft draft) => string.Join('\n', draft.Chapters(asItIs: false).SelectMany(chapter => chapter.Blocks).Select(block => block.Text));

    [Fact]
    public void AWordClaudeReadsGoesIntoTheText()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas"), 0).Paragraph(Boats));

        var draft = Answered(pages, """{"answers": [{"n": 1, "word": "ideas."}]}""");

        Assert.Empty(draft.ToCheck);
        Assert.StartsWith(Harbor, TextOf(draft));
    }

    [Fact]
    public void TheCheapModelIsNotBelievedAboutAnotherWordAltogether()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas"), 0).Paragraph(Boats));

        Assert.Single(Answered(pages, """{"answers": [{"n": 1, "word": "breakfast."}]}""", last: false).Doubts);
        Assert.Empty(Answered(pages, """{"answers": [{"n": 1, "word": "breakfast."}]}""").Doubts);
    }

    [Fact]
    public void AGreekWordWaitsForTheOwnerToLookAtIt()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("ideas", "¿IXOYE"), 0).Paragraph(Boats));

        var draft = Answered(pages, """{"answers": [{"n": 1, "word": "ΙΧΘΥΣ."}]}""");

        var check = Assert.Single(draft.ToCheck);
        Assert.Null(check.Doubt);
        Assert.Empty(Draft(pages, draft.Making.Checked(check.Fix!)).ToCheck);
        Assert.Contains("ΙΧΘΥΣ.", TextOf(draft));
    }

    [Theory]
    [InlineData("""{"answers": [{"n": 1, "word": null}]}""")]
    [InlineData("""{"answers": [{"n": 4, "word": "ideas."}]}""")]
    [InlineData("""{"answers": []}""")]
    public void NoSureAnswerLeavesTheDoubt(string reply) =>
        Assert.Single(Answered(Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas"), 0).Paragraph(Boats)), reply).ToCheck);

    [Fact]
    public void AReplyThatIsNotOneIsNull()
    {
        var draft = Draft(Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas"), 0).Paragraph(Boats)));

        Assert.Null(BookAsks.Read("I can’t see it.", BookAsks.Of(draft.Doubts, draft.Pages)[0], draft.Ids, draft.Pages, true));
    }

    [Fact]
    public void ANoteGoesWhereClaudeSaysItsNumberStands()
    {
        // Nobody saw the number in the text.
        var pages = Among(Headed().Paragraph(Harbor, 0).Paragraph(Boats).Foot("^1^ The log of the harbor master gives the third of January."));

        var draft = Answered(pages, """{"answers": [{"n": 1, "after": "of the net loft,", "mark": "1"}]}""");

        Assert.Empty(draft.Doubts);
        var chapter = draft.Chapters(asItIs: false).First();
        var cited = chapter.Blocks.Single(block => block.Pieces.Any(piece => piece.Kind == PieceOfText.Note));
        Assert.EndsWith("of the net loft,", cited.Pieces[0].Value);
        Assert.Equal("The log of the harbor master gives the third of January.", Assert.Single(chapter.Notes).Text);
    }

    [Fact]
    public void WordsThatStandInTwoPlacesPlaceNothing()
    {
        var pages = Among(Headed().Paragraph(Harbor, 0).Paragraph(Harbor).Foot("^1^ The log of the harbor master gives the third of January."));

        Assert.Single(Answered(pages, """{"answers": [{"n": 1, "after": "had his own ideas.", "mark": "1"}]}""").Doubts);
    }

    [Fact]
    public void AMarkThatIsNotOneGoes()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats.Replace("loft,", "loft,^2^")).Paragraph(Ropes.Replace("stove", "stove^9^"))
            .Foot("^1^ The log of the harbor master gives the third of January.", "^2^ The loft burned down in the spring."));

        var draft = Answered(pages, """{"answers": [{"n": 1, "isNote": false}]}""");

        Assert.Empty(draft.Doubts);
        Assert.Contains(Ropes, TextOf(draft));
    }

    [Fact]
    public void ABlankPageIsAskedAboutOnce()
    {
        var pages = Among(Headed().Paragraph(Harbor, 0).Paragraph(Boats), new Typesetter());

        Assert.Empty(Answered(pages, """{"answers": [{"n": 1, "blank": true}]}""").Doubts);
        Assert.Single(Answered(pages, """{"answers": [{"n": 1, "blank": false}]}""").Doubts);
    }

    [Fact]
    public void WhatNobodyCouldReadGoesInAsAPictureOfItself()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("own ideas", "¿owm ¿idcas"), 0).Paragraph(Boats), new Typesetter());

        var blocks = Draft(pages).Chapters(asItIs: true).First().Blocks;

        var cut = Assert.Single(blocks[0].Pieces, piece => piece.Kind == PieceOfText.Cut);
        Assert.Equal(("owm idcas.", 0), (cut.Value, cut.Place!.Value.Page));
        Assert.Contains(blocks, block => block is { Kind: BlockKind.Picture, Page: 1 });
    }

    [Fact]
    public void ADoubtIsAskedOfEachModelOnceAndTheOwnerCanLetItBe()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas"), 0).Paragraph(Boats));
        var draft = Draft(pages);
        var key = draft.KeyOf(draft.Doubts[0]);

        Assert.Single(draft.NotAsked(1));
        Assert.Empty(Draft(pages, BookMaking.Fresh.HavingAsked([key], 1)).NotAsked(1));
        Assert.Single(Draft(pages, BookMaking.Fresh.HavingAsked([key], 1)).NotAsked(2));
        Assert.Empty(Draft(pages, BookMaking.Fresh.With([new PageFix("p0", FixKind.LetBe, draft.Doubts[0].Where, $"{DoubtKind.Word}")])).Doubts);
    }

    [Fact]
    public void WhatWasPutRightIsReadBack()
    {
        var making = BookMaking.Fresh.With([new PageFix("p1", FixKind.Word, new Box(1.1, 2.2, 3.3, 4.4), "ideas.", true)]).HavingAsked(["p1/x"], 2) with { Made = true };

        var read = BookMaking.Read(making.Write());

        Assert.Equal(making.Fixes, read.Fixes);
        Assert.Equal((2, true), (read.Asked["p1/x"], read.Made));
        Assert.Empty(BookMaking.Read("{ not json").Fixes);
    }

    [Fact]
    public void ABookPutTogetherAgainSaysWhatItWouldHaveSaidAfresh()
    {
        var pages = Among(Headed().Paragraph(Harbor.Replace("ideas", "¿idcas").Replace("year", "¿ycat"), 0).Paragraph(Boats));
        var memory = new BookMemory();
        var before = Draft(pages, memory: memory);
        var making = BookMaking.Fresh.With([new PageFix("p0", FixKind.Word, before.Doubts[0].Where, "year")]);

        var (again, afresh) = (Draft(pages, making, memory), Draft(pages, making));

        Assert.Equal((2, 1), (before.Doubts.Count, again.Doubts.Count));
        Assert.Equal(afresh.Doubts.Select(afresh.KeyOf), again.Doubts.Select(again.KeyOf));
        Assert.Equal(afresh.Contents, again.Contents);
        Assert.Equal(TextOf(afresh), TextOf(again));
    }

    [Fact]
    public void AFewDoubtsCostAFewCents()
    {
        PageDoubt Doubt(DoubtKind kind, int page) => new(page, kind, "x", "x", default, [page]);

        var cents = BookAsks.Cents([.. Enumerable.Range(0, 15).Select(i => Doubt(DoubtKind.Word, i)), .. Enumerable.Range(20, 10).Select(i => Doubt(DoubtKind.NoteWithoutPlace, i))]);

        Assert.InRange(cents, 2, 8);
        Assert.Equal(0, BookAsks.Cents([]));
    }
}
