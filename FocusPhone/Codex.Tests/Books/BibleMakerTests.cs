using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>A study Bible's pages, with every word of them invented.</summary>
public sealed class BibleMakerTests
{
    private const double Body = 16;
    private const double Small = 9;
    private const double Notes = 14;

    private static Typesetter Page(string head) => new Typesetter { Left = 80, Right = 950 }.Line(head, size: 13, above: -50);

    private static Typesetter Left(Typesetter page) => page.Column(80, 430, 130);

    private static Typesetter Right(Typesetter page) => page.Column(470, 820, 130);

    private static Typesetter References(Typesetter page) => page.Column(850, 950, 130);

    private static Typesetter Foot(Typesetter page) => page.Rule(1000).Column(80, 495, 1010);

    // The end of one chapter and the start of the next, with everything a study Bible sets round them.
    private static ReadPage Lamps()
    {
        var page = Page("1 KINGS 17:22");
        Left(page).Paragraph("of the lamps by the door. ^22^And the keeper heard the bell and the boats came in to the wall, and the ropes were made fast.", 0, Body)
            .Paragraph("^23^And the keeper took the lamp and went down from the upper room into the yard, and the men stood round the fire and said, ^24^“Now the ice is gone and the river is open to us.”", 24, Body)
            .Line("The Bell at the Ford", size: Body, above: 20)
            .Chapter(18, "After many days a word came to the keeper in the third winter, saying, “Go and ring the bell.” ^2^So he went to ring it.^1^ Now the frost was hard in the hills.", Body);
        Right(page).Paragraph("^3^And the keeper called the miller, who was over the stores. ^4^The miller had hidden bread in the barn, and he gave it to all the men who came.", 24, Body)
            .Paragraph("^5^And the keeper said, “Go through the land to every spring, and it may be we shall find grass.” ^6^So they went out by two roads, one to the hill and one to the shore.", 24, Body);
        References(page).Line("22^a^Judg. 3:4", size: Small).Line("See ch. 2:7", 8, Small).Line("^b^[Luke 7:1]", 8, Small).Line("Chapter 18", size: Small, above: 6).Line("3^c^ver. 12", size: Small);
        page.Column(80, 430, 930).Line("^1^Or strike it", size: Small);
        Foot(page).Paragraph("17:23 The keeper took the lamp. A lamp in the old days burned oil and had to be carried with care by those who went down.", 24, Notes)
            .Column(515, 930, 1010).Paragraph("18:3 The miller. Mills stood by the ford in those years, and the miller kept the stores of the whole town.", 24, Notes);
        return page.Page();
    }

    private static ReadPage Article(string title) => new Typesetter().Centered(title, 30).Paragraph("Every ford had a bell once, and most of them had a keeper who lived beside it. The work was cold and it was badly paid, and still it went from father to son.")
        .Paragraph("When the bridges came the bells were sold, and few people can now say where any of them went.").Page();

    private static ReadPage Shore(int from = 7, bool lost = false)
    {
        var page = Page($"1 KINGS 18:{from}");
        string Number(int verse) => lost && verse == from + 2 ? "" : $"^{verse}^";
        Left(page).Paragraph($"{Number(from)}And as the miller was on the shore road, the keeper met him there and knew him. {Number(from + 1)}And he said, “It is I. Go and tell the men.” {Number(from + 2)}And the miller said, “How have I done wrong in this?”", 24, Body)
            .Paragraph($"{Number(from + 3)}And the keeper would not answer him, and they went on together as far as the wall and sat down there to rest a while in the sun.", 24, Body);
        Right(page).Paragraph($"{Number(from + 4)}And now you say, “Go and tell the men.” {Number(from + 5)}And as soon as I am gone from you the wind will turn, and I shall not know where to look for you.", 24, Body)
            .Paragraph($"{Number(from + 6)}Has nobody told you what I did when the water rose, and how I carried bread to a hundred men in the caves above the ford?", 24, Body);
        Foot(page).Paragraph($"18:{from} The shore road. This road ran under the cliff, and it was open only when the tide was out and the ice had gone.", 24, Notes);
        return page.Page();
    }

    private static string Text(BookBlock block) => string.Concat(block.Pieces.Select(piece => piece.Kind switch
    {
        PieceOfText.Verse => $"[{piece.Value}]",
        PieceOfText.Note => "{" + piece.Value + "}",
        PieceOfText.LineEnd => " / ",
        _ => piece.Value,
    }));

    private static ScannedBook Made(params ReadPage[] pages) => BookMaker.Make(pages);

    [Fact]
    public void EveryVerseIsNumberedInItsChapter()
    {
        var book = Made(Lamps(), Shore());

        Assert.Equal(["1 Kings 17", "1 Kings 18"], book.Chapters.Select(chapter => chapter.Name));
        Assert.All(book.Chapters, chapter => Assert.Equal("1 Kings", chapter.Group));
        Assert.Equal(["22", "23", "24"], Verses(book.Chapters[0]));
        Assert.Equal(Enumerable.Range(2, 12).Select(verse => $"{verse}"), Verses(book.Chapters[1]));
        Assert.Equal("[23]And the keeper took the lamp and went down from the upper room into the yard, and the men stood round the fire and said, [24]“Now the ice is gone and the river is open to us.”", Text(book.Chapters[0].Blocks[1]));
        Assert.Empty(book.Doubts);
    }

    private static IEnumerable<string> Verses(BookChapter chapter) => chapter.Blocks.SelectMany(block => block.Pieces).Where(piece => piece.Kind == PieceOfText.Verse).Select(piece => piece.Value);

    [Fact]
    public void AHeadingBelongsToTheChapterItOpens()
    {
        var chapter = Made(Lamps(), Shore()).Chapters[1];

        Assert.Equal((BlockKind.Section, "The Bell at the Ford"), (chapter.Blocks[0].Kind, chapter.Blocks[0].Text));
        Assert.StartsWith("After many days a word came to the keeper in the third winter, saying, “Go and ring the bell.” [2]So he went to ring it.{", Text(chapter.Blocks[1]));
    }

    [Fact]
    public void ReferencesStandWithTheirVerseWithoutTheirLetters()
    {
        var book = Made(Lamps(), Shore());

        Assert.Equal([new VerseReferences(22, "Judg. 3:4 See ch. 2:7 [Luke 7:1]")], book.Chapters[0].Scripture!.References);
        Assert.Equal([new VerseReferences(3, "ver. 12")], book.Chapters[1].Scripture!.References);
    }

    [Fact]
    public void ATranslatorsNoteIsTiedToItsWord()
    {
        var chapter = Made(Lamps(), Shore()).Chapters[1];

        var note = Assert.Single(chapter.Notes);
        Assert.Equal(("1", "Or strike it"), (note.Mark, note.Text));
        Assert.Contains("ring it.{" + note.Id + "} Now", Text(chapter.Blocks[1]));
    }

    [Fact]
    public void ReferencesThatRunOnUnderTheTranslatorsNotesAreNoneOfThem()
    {
        var page = Page("1 KINGS 18:7");
        Left(page).Paragraph("^7^And as the miller was on the shore road, the keeper met him there^1^ and knew him. ^8^And he said, “It is I. Go and tell the men.”^2^ ^9^And the miller said, “How have I done wrong in this?”", 24, Body)
            .Paragraph("^10^And the keeper would not answer him, and they went on together as far as the wall and sat down there to rest a while in the sun.", 24, Body)
            .Sink(20).Line("^1^Or by the wall ^2^Or the crew", size: Small).Line("^k^ch. 2:1, 3; See 1 Chr. 4:21; Judg. 5:3", size: Small, above: 6);
        Right(page).Paragraph("^11^And now you say, “Go and tell the men.” ^12^And as soon as I am gone from you the wind will turn, and I shall not know where to look for you.", 24, Body)
            .Paragraph("^13^Has nobody told you what I did when the water rose, and how I carried bread to a hundred men in the caves above the ford?", 24, Body);
        Foot(page).Paragraph("18:7 The shore road. This road ran under the cliff, and it was open only when the tide was out and the ice had gone.", 24, Notes);

        var notes = Made(page.Page(), Shore(14)).Chapters[0].Notes;

        Assert.Equal([("1", "Or by the wall"), ("2", "Or the crew")], notes.Select(note => (note.Mark, note.Text)));
    }

    [Fact]
    public void StudyNotesFollowTheirOwnChapter()
    {
        var book = Made(Lamps(), Shore());

        var first = Assert.Single(book.Chapters[0].Scripture!.Study);
        Assert.Equal(("17:23", 23), (first.Place, first.Verse));
        Assert.Equal("The keeper took the lamp. A lamp in the old days burned oil and had to be carried with care by those who went down.", Assert.Single(first.Blocks).Text);
        Assert.Equal(["18:3", "18:7"], book.Chapters[1].Scripture!.Study.Select(note => note.Place));
    }

    [Fact]
    public void AnArticleThatBreaksInWaitsForTheChaptersEnd()
    {
        var book = Made(Lamps(), Article("The Bells of the Ford"), Article("More About Bells"), Shore());

        var chapter = book.Chapters[1];
        Assert.Equal(2, book.Chapters.Count);
        Assert.Equal(Enumerable.Range(2, 12).Select(verse => $"{verse}"), Verses(chapter));
        var blocks = chapter.Scripture!.Articles.SelectMany(article => article.Blocks).ToList();
        Assert.Contains(blocks, block => block.Text.StartsWith("Every ford had a bell once", StringComparison.Ordinal));
        Assert.DoesNotContain(chapter.Blocks, block => block.Text.Contains("bridges", StringComparison.Ordinal));
        Assert.Equal(3, blocks.Max(block => block.Page) + 1);
    }

    [Fact]
    public void ALostNumberIsAskedAndPutRight()
    {
        var pages = new[] { Shore(), Shore(14, lost: true) };
        var book = Made(pages);

        var doubt = Assert.Single(book.Doubts);
        Assert.Equal((1, DoubtKind.VerseWithoutPlace, "16", "1 Kings 18:16"), (doubt.Page, doubt.Kind, doubt.Subject, doubt.Words));

        var ask = Assert.Single(BookAsks.Of(book.Doubts, pages));
        Assert.Contains("1 Kings 18:16", BookAsks.Question(doubt, 1));
        var fixes = BookAsks.Read("""{"answers": [{"n": 1, "opens": "And the miller said, “How"}]}""", ask, ["a", "b"], pages, last: true)!;
        var again = Made(pages[0], PageFixes.Apply(pages[1], fixes));

        Assert.Empty(again.Doubts);
        Assert.Contains("[16]And the miller said", string.Concat(again.Chapters[0].Blocks.Select(Text)));
    }

    [Fact]
    public void APoemKeepsItsLinesAndItsStanzas()
    {
        var page = Page("PSALM 130:7");
        Left(page).Line("^7^O harbor, hope in the ice!", size: Body).Line("For with the ice there is", 48, Body).Line("a long quiet,", 88, Body).Line("and with it a white road.", 48, Body)
            .Line("^8^And it will carry us", size: Body).Line("from every weariness.", 48, Body)
            .Line("I Have Stilled My Boat", size: Body, above: 30)
            .Line("A SONG OF THE FORD. OF THE KEEPER.", 0, 10)
            .Chapter(131, "O harbor, my boat is still", Body).Line("on the dark water;", 112, Body).Line("I do not ask for wind", 48, Body);
        Right(page).Line("^2^But I have tied my ropes", size: Body).Line("like a child at the wall;", 48, Body).Line("like a child in the evening", 48, Body)
            .Line("^3^O harbor, hope in it", size: Body, above: 30).Line("from this day and always.", 48, Body);
        var second = Page("PSALM 132:4");
        Left(second).Line("^4^I will not give sleep to", size: Body).Line("my eyes tonight,", 48, Body).Line("^5^until I find a mooring", size: Body).Line("for the old boat.", 48, Body).Line("^6^See, we heard of it", size: Body).Line("in the hills.", 48, Body);

        var book = Made(page.Page(), second.Page());

        Assert.Equal(["Psalm 130", "Psalm 131", "Psalm 132"], book.Chapters.Select(chapter => chapter.Name));
        Assert.Equal("[7]O harbor, hope in the ice! / For with the ice there is a long quiet, / and with it a white road. / [8]And it will carry us / from every weariness.", Text(Assert.Single(book.Chapters[0].Blocks)));
        Assert.Equal([BlockKind.Section, BlockKind.Paragraph, BlockKind.Poem, BlockKind.Poem], book.Chapters[1].Blocks.Select(block => block.Kind));
        Assert.Equal("I Have Stilled My Boat", book.Chapters[1].Blocks[0].Text);
        Assert.Equal("[3]O harbor, hope in it / from this day and always.", Text(book.Chapters[1].Blocks[3]));
    }

    [Fact]
    public void ABooksIntroductionStandsBeforeItsFirstChapter()
    {
        var intro = new Typesetter().Centered("AMOS", 34).Paragraph("This book was set down by a herdsman, and it is short and plain and angry. Nobody in the hills had asked him for it.").Page();
        var amos = Page("AMOS 1:1");
        Left(amos).Chapter(1, "The words of the herdsman, which he spoke at the ford. ^2^And he said that the hills would dry. ^3^And the men would not hear it.", Body)
            .Paragraph("^4^So he went down to the shore and spoke there. ^5^And they heard him there, and some of them wrote it down.", 24, Body);

        var book = Made(Lamps(), Shore(), intro, amos.Page());

        Assert.Equal(["1 Kings 17", "1 Kings 18", "Introduction to Amos", "Amos 1"], book.Chapters.Select(chapter => chapter.Name));
        Assert.Equal("Amos", book.Chapters[2].Group);
        Assert.StartsWith("This book was set down", book.Chapters[2].Blocks[0].Text);
        Assert.Equal(["2", "3", "4", "5"], Verses(book.Chapters[3]));
    }

    private static ReadPage Amos(int from)
    {
        var page = Page($"AMOS 1:{from}");
        Left(page).Paragraph($"^{from}^So he went down to the shore and spoke there. ^{from + 1}^And they heard him there, and some of them wrote ¿zzq down. ^{from + 2}^Nobody else came.", 24, Body);
        return page.Page();
    }

    [Fact]
    public void OnlyTheBookThatWasPutRightIsMadeAgain()
    {
        ReadPage[] pages = [Lamps(), Shore(), Shore(14), Amos(3), Amos(6)];
        var asked = new List<int>();
        var read = new PagesAsAsked(pages.Length, i => { asked.Add(i); return pages[i]; });
        string[] ids = ["a", "b", "c", "d", "e"];
        var memory = new BookMemory();
        var before = BookDraft.Of(ids, read, BookMaking.Fresh, memory);
        Assert.Equal([3, 4], before.Doubts.Select(doubt => doubt.Page));

        asked.Clear();
        var again = BookDraft.Of(ids, read, BookMaking.Fresh.With([new PageFix("d", FixKind.Word, before.Doubts[0].Where, "it")]), memory);

        Assert.Equal([4], again.Doubts.Select(doubt => doubt.Page));
        Assert.Equal([3, 3, 4], asked);
        asked.Clear();
        Assert.Equal("1 Kings 17", again.Chapters(asItIs: false).First().Name);
        Assert.Equal([0, 1, 2], asked);
        Assert.Equal(["1 Kings 17", "1 Kings 18", "Amos 1"], again.Chapters(asItIs: false).Select(chapter => chapter.Name));

        // One the owner let be changes nothing in the text.
        asked.Clear();
        Assert.Empty(BookDraft.Of(ids, read, again.Making.With([new PageFix("e", FixKind.LetBe, again.Doubts[0].Where, $"{DoubtKind.Word}")]), memory).Doubts);
        Assert.Empty(asked);
    }

    [Fact]
    public void ACommentaryIsNotTakenForABible()
    {
        ReadPage Commentary(int verse) => new Typesetter().Head($"AMOS 1:{verse}", "THE HERDSMAN").Paragraph("The writer now turns to the hill towns, and what he says to them is hard. He has seen their barns and he has seen their poor.")
            .Paragraph("It should be read beside the older songs of the ford, which say much the same.").Page();

        Assert.False(BibleMaker.IsBible([Commentary(3), Commentary(5), Commentary(9)]));
        Assert.True(BibleMaker.IsBible([Lamps(), Shore()]));
    }
}
