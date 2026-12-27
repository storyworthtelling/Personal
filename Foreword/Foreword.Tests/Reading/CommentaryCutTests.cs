using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Xunit;

namespace Foreword.Tests.Reading;

public class CommentaryCutTests
{
    private static readonly int Corinthians = Book("1 Corinthians");

    private static int Book(string name) => BibleCanon.Books.ToList().FindIndex(book => book.Name == name);

    private static BookBlock Head(string text) => new(BlockKind.Section, [new TextPiece(PieceOfText.Words, text)], 0);

    private static BookBlock Say(string text, string? note = null) =>
        new(BlockKind.Paragraph, note is null ? [new TextPiece(PieceOfText.Words, text)] : [new TextPiece(PieceOfText.Words, text), new TextPiece(PieceOfText.Note, note)], 0);

    private static BookChapter Chapter(string title, params BookBlock[] blocks) => new("", title, blocks, []);

    private static string Said(IReadOnlyList<BookChapter> cut) => string.Join(" # ", cut.Select(part => string.Join(" / ", part.Blocks.Select(block => block.Text).Prepend(part.Name))));

    private static string Cut(int chapter, bool byVerse, params BookChapter[] book) => Said(CommentaryCut.For(book, [Corinthians], Corinthians, chapter, byVerse));

    [Theory]
    [InlineData("1 Corinthians 14:1–25", 14, 1, 14, 25, true)]
    [InlineData("1 CORINTHIANS 14.1-5", 14, 1, 14, 5, true)]
    [InlineData("First Corinthians 12:31b–13:13", 12, 31, 13, 13, true)]
    [InlineData("1 Cor. 14:26–33a", 14, 26, 14, 33, true)]
    [InlineData("ii. Speaking and hearing (14:1–25)", 14, 1, 14, 25, false)]
    [InlineData("Order in the meeting (14:26–33, 36–40)", 14, 26, 14, 40, false)]
    [InlineData("1 Corinthians 13–14", 13, 1, 14, 40, true)]
    public void AHeadingSaysWhatItIsAbout(string heading, int fromChapter, int fromVerse, int toChapter, int toVerse, bool alone)
    {
        Assert.Equal(new VerseSpan(Corinthians, fromChapter, fromVerse, toChapter, toVerse), HeadingReference.Find(heading, Corinthians, out var only));
        Assert.Equal(alone, only);
    }

    [Theory]
    [InlineData("3.2 A numbered heading")]
    [InlineData("Introduction")]
    [InlineData("Part 14")]
    [InlineData("The year 1985")]
    public void AHeadingAboutNothingSaysNothing(string heading) => Assert.Null(HeadingReference.Find(heading, Corinthians, out _));

    [Fact]
    public void ASectionIsPrintedWithItsSubheadings()
    {
        var book = new[]
        {
            Chapter("Introduction", Say("Front matter."), Head("The city"), Say("Its harbor.")),
            Chapter("Commentary", Head("Love (13:1–13)"), Say("On thirteen."), Head("Speech (14:1–25)"), Say("On fourteen."), Head("A word on tongues"), Say("More."), Head("Order (14:26–40)"), Say("The end.")),
            Chapter("Index", Say("Boats, 14")),
        };

        Assert.Equal("Speech (14:1–25) / On fourteen. / A word on tongues / More. # Order (14:26–40) / The end.", Cut(14, true, book));
        Assert.Equal("", Cut(15, true, book));
    }

    [Fact]
    public void ThePassageOnALineOfItsOwnBelongsToTheHeadingOverIt()
    {
        Assert.Equal("Everyone brings something / 1 Corinthians 14:26–40 / Words.",
            Cut(14, false, Chapter("Everyone brings something", Say("1 Corinthians 14:26–40"), Say("Words."))));
        Assert.Equal("Everyone brings something / 1 Corinthians 14:26–40 / Words.",
            Cut(14, false, Chapter("Everyone brings something", Head("1 Corinthians 14:26–40"), Say("Words."))));
        Assert.Equal("1 Corinthians 14.26–40 / Everyone brings something / Words.",
            Cut(14, false, Chapter("1 Corinthians 14.26–40", Head("Everyone brings something"), Say("Words."))));
    }

    [Fact]
    public void ASectionOverAChapterBreakIsReadWholeWithTheChapterThatHasMoreOfIt()
    {
        var ahead = Chapter("1 Corinthians 10:23–11:1", Say("Mostly ten."));
        var waits = Chapter("1 Corinthians 12:31–13:13", Say("Mostly thirteen."));

        Assert.Equal("1 Corinthians 10:23–11:1 / Mostly ten.", Cut(10, false, ahead, waits));
        Assert.Equal("", Cut(11, false, ahead, waits));
        Assert.Equal("", Cut(12, false, ahead, waits));
        Assert.Equal("1 Corinthians 12:31–13:13 / Mostly thirteen.", Cut(13, false, ahead, waits));
    }

    [Fact]
    public void AVerseByVerseCommentaryStopsAfterTheChaptersLastVerse()
    {
        var book = Chapter("Commentary", Head("Freedom (10:23–11:1)"), Say("An opening thought."), Say("23. On twenty-three."), Say("1. A list inside it."), Say("31–33. The last of ten."), Head("The turn"), Say("11:1. On the next chapter."), Say("Its second paragraph."));

        Assert.Equal("Freedom (10:23–11:1) / An opening thought. / 23. On twenty-three. / 1. A list inside it. / 31–33. The last of ten.", Cut(10, true, book));
        Assert.Equal("Freedom (10:23–11:1), continued / The turn / 11:1. On the next chapter. / Its second paragraph.", Cut(11, true, book));
        Assert.StartsWith("Freedom (10:23–11:1), continued / 1. On", Cut(11, true, Chapter("C", Head("Freedom (10:23–11:1)"), Say("33. The last."), Say("1. On the next."))));
        // Read whole when it isn't known to go verse by verse.
        Assert.Equal("", Cut(11, false, book));
    }

    [Fact]
    public void ASectionWhoseTurnCantBeFoundIsReadWhole()
    {
        var book = Chapter("Commentary", Head("Freedom (10:23–11:1)"), Say("No verse is named here."));

        Assert.NotEqual("", Cut(10, true, book));
        Assert.Equal("", Cut(11, true, book));
    }

    [Fact]
    public void TheHeadingOverSeveralSectionsIsReadOnceWhereItOpens()
    {
        var book = Chapter("Commentary", Head("Worship (11:2–14:40)"), Say("What is ahead."), Head("Heads (11:2–16)"), Say("One."), Head("Supper (11:17–34)"), Say("Two."), Head("Gifts (12:1–31)"), Say("Three."));

        Assert.StartsWith("Worship (11:2–14:40) / What is ahead. # Heads", Cut(11, true, book));
        Assert.Equal("Gifts (12:1–31) / Three.", Cut(12, true, book));
    }

    [Fact]
    public void OnlyTheNotesThatAreCitedComeAlong()
    {
        var notes = new[] { new BookNote("n1", "1", [Say("Kept.")], 0), new BookNote("n2", "2", [Say("Left.")], 0) };
        var cut = CommentaryCut.For([new BookChapter("", "Commentary", [Head("A (14:1–40)"), Say("Here", "n1"), Head("B (15:1–58)"), Say("There", "n2")], notes)], [Corinthians], Corinthians, 14, true);

        Assert.Equal(["n1"], Assert.Single(cut).Notes.Select(note => note.Id));
    }

    [Fact]
    public void SectionsAreSetTogetherWithTheirOwnNotes()
    {
        var whole = CommentaryCut.Together([
            new BookChapter("3", "One", [Say("Here", "n1")], [new BookNote("n1", "1", [Say("First.")], 0)]),
            new BookChapter("", "Two", [Say("There", "n1")], [new BookNote("n1", "1", [Say("Second.")], 0)])]);

        Assert.Equal("3. One", whole.Name);
        Assert.Equal(["Here", "Two", "There"], whole.Blocks.Select(block => block.Text));
        Assert.Equal(["0-n1", "1-n1"], whole.Notes.Select(note => note.Id));
        Assert.Equal("1-n1", whole.Blocks[2].Pieces[^1].Value);
    }

    [Fact]
    public void AVolumeOfTwoBooksKnowsWhichItIsIn()
    {
        int[] both = [Book("1 Thessalonians"), Book("2 Thessalonians")];
        BookChapter[] book = [Chapter("1 Thessalonians", Head("Greeting (1:1)"), Say("First.")), Chapter("2 Thessalonians", Head("Greeting (1:1–2)"), Say("Second."))];

        Assert.Equal("Greeting (1:1) / First.", Said(CommentaryCut.For(book, both, both[0], 1, true)));
        Assert.Equal("Greeting (1:1–2) / Second.", Said(CommentaryCut.For(book, both, both[1], 1, true)));
    }

    [Theory]
    [InlineData("1 Corinthians", "1 Corinthians")]
    [InlineData("Paul for Everyone: 1 Corinthians", "1 Corinthians")]
    [InlineData("1 & 2 Thessalonians", "1 Thessalonians,2 Thessalonians")]
    [InlineData("1 and 2 Timothy and Titus", "1 Timothy,2 Timothy,Titus")]
    [InlineData("Paul for Everyone: The Prison Letters", "Ephesians,Philippians,Colossians,Philemon")]
    [InlineData("The Letters of John", "1 John,2 John,3 John")]
    [InlineData("John for Everyone, Part 1", "John")]
    [InlineData("Song of Songs", "Song of Solomon")]
    [InlineData("The Harbor Winter", "")]
    public void ATitleNamesItsBooks(string title, string books) => Assert.Equal(books, string.Join(",", BibleBooksNamed.In(title).Select(book => BibleCanon.Books[book].Name)));

    [Fact]
    public void ATitleThatDoesntSayIsToldByTheHeadings()
    {
        var book = Chapter("Commentary", Head("1 Corinthians 1:1–9"), Head("1 Corinthians 1:10–17"), Head("1 Corinthians 2:1–5"), Head("As Acts 18:1–17 has it"));

        Assert.Equal([Corinthians], CommentaryCut.Covers([book]));
    }
}
