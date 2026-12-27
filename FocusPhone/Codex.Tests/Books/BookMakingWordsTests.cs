using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class BookMakingWordsTests
{
    private static readonly Box Somewhere = new(100, 200, 180, 220);

    private static BookDraft Draft(int pages, params PageDoubt[] doubts) => new([.. Enumerable.Range(0, pages).Select(i => $"p{i}")],
        [.. Enumerable.Range(0, pages).Select(_ => new ReadPage(1000, 1500, []))], new BookContents(), doubts, BookMaking.Fresh);

    private static PageDoubt Word(int page) => new(page, DoubtKind.Word, "idcas.", "had his own idcas.", Somewhere, [page]);

    [Fact]
    public void TheCostIsSaidBeforeAnythingIsSpent()
    {
        Assert.Equal("312 pages are settled, so the book costs nothing to make.", BookMakingWords.Settled(Draft(312), hasKey: true));
        Assert.Matches("^287 pages are settled, 25 need Claude, (about \\d¢|under 1¢)\\.$", BookMakingWords.Settled(Draft(312, [.. Enumerable.Range(0, 25).Select(Word)]), hasKey: true));
        Assert.Equal("1 page is settled, 1 needs a look from you. There’s no Claude key on this phone.", BookMakingWords.Settled(Draft(2, Word(1)), hasKey: false));
    }

    [Theory]
    [InlineData(0.2, "under 1¢")]
    [InlineData(5.3, "about 5¢")]
    [InlineData(132, "about $1.32")]
    public void MoneyIsRoundedAsAPersonWould(double cents, string said) => Assert.Equal(said, BookMakingWords.Cost(cents));

    [Fact]
    public void TheLandedBookSaysWhereItIs()
    {
        Assert.Equal("In Drive", BookMakingWords.Where(forTablet: false, owed: false));
        Assert.Equal("In Drive, and on its way to the reMarkable", BookMakingWords.Where(forTablet: true, owed: true));
        Assert.Equal("In Drive and on the reMarkable", BookMakingWords.Where(forTablet: true, owed: false));
    }

    [Fact]
    public void EachCheckSaysWhatIsWrong()
    {
        string Wrong(PageDoubt? doubt, PageFix? fix = null) => BookMakingWords.Check(new BookCheck(0, doubt, fix)).Wrong;

        Assert.Equal("Note 71 has no number in the text", Wrong(new PageDoubt(0, DoubtKind.NoteWithoutPlace, "71", "The lifeboat was the second to…", Somewhere, [0])));
        Assert.Equal("A small mark with no note", Wrong(new PageDoubt(0, DoubtKind.PlaceWithoutNote, "?", "", Somewhere, [0])));
        Assert.Equal("The number of 1 Kings 18:16 wasn’t made out", Wrong(new PageDoubt(0, DoubtKind.VerseWithoutPlace, "16", "1 Kings 18:16", default, [0])));
        Assert.Equal("A Greek word, read by Claude", Wrong(null, new PageFix("p", FixKind.Word, Somewhere, "ΙΧΘΥΣ", true)));
        Assert.Equal("A Hebrew word, read by Claude", Wrong(null, new PageFix("p", FixKind.Word, Somewhere, "חֶסֶד", true)));
    }

    [Fact]
    public void ContentsCountsWhatTheBookHas()
    {
        var note = new BookNote("n1", "1", [], 0);
        var picture = new BookBlock(BlockKind.Picture, [], 0, Somewhere);
        var book = new ScannedBook([new BookChapter("1", "The Long Freeze", [picture], [note, note with { Id = "n2" }]), new BookChapter("2", "The Thaw", [picture], [])], []);

        Assert.Equal(["2 chapters", "2 footnotes, no endnotes", "2 pictures"], BookMakingWords.Contents(BookContents.Of(book)));
        var bible = new BookChapter("", "Amos 1", [], [note with { Id = "b0n1" }]) { Scripture = new ScriptureChapter(29, 1, [], [new StudyNote("1:3", 3, []), new StudyNote("1:4", 4, [])], []) };
        Assert.Equal(["1 chapter", "1 footnote, no endnotes", "2 study notes"], BookMakingWords.Contents(BookContents.Of(new ScannedBook([bible with { Blocks = [picture with { Kind = BlockKind.Paragraph }] }], []))));
        Assert.Equal(["No notes"], BookMakingWords.Contents(BookContents.Of(new ScannedBook([], []))));
    }
}
