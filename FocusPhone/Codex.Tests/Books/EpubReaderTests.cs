using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class EpubReaderTests
{
    private static readonly EpubDetails Details = new("urn:scan:harbor", "Boats & Ice", "Mara Lind", new DateTimeOffset(2026, 12, 27, 7, 0, 0, TimeSpan.Zero), Cover: [1, 2, 3]);

    private static TextPiece Words(string text) => new(PieceOfText.Words, text);

    private static BookBlock Block(BlockKind kind, params TextPiece[] pieces) => new(kind, pieces, 0);

    private static readonly BookChapter Plain = new("1", "The Long Freeze",
    [
        Block(BlockKind.Section, Words("January")),
        Block(BlockKind.Paragraph, Words("The harbor froze"), new TextPiece(PieceOfText.Note, "n1"), Words(" in <January>, said "), new TextPiece(PieceOfText.Cut, "Elda", new PagePlace(3, new Box(0, 0, 9, 9))), Words(".")),
        Block(BlockKind.Quotation, Words("Nobody sailed.")),
        Block(BlockKind.Break),
        new BookBlock(BlockKind.Picture, [], 4, new Box(0, 0, 1, 1)),
        Block(BlockKind.Poem, Words("The ice came down"), new TextPiece(PieceOfText.LineEnd, ""), Words("the river")),
    ], [new BookNote("n1", "1", [Block(BlockKind.Paragraph, Words("The log says the third.")), Block(BlockKind.Paragraph, Words("Twice."))], 0)]);

    private static readonly BookChapter Scripture = new("", "Ruth 2",
    [
        Block(BlockKind.Section, Words("In the field")),
        Block(BlockKind.Paragraph, new TextPiece(PieceOfText.Verse, "1"), Words("Invented words. "), new TextPiece(PieceOfText.Verse, "2"), Words("And more.")),
    ], [])
    {
        Group = "Ruth",
        Scripture = new ScriptureChapter(7, 2, [new VerseReferences(1, "Isaiah 1:1; Joel 2:2"), new VerseReferences(2, "Amos 3:3")],
            [new StudyNote("2:1", 1, [Block(BlockKind.Paragraph, Words("A note.")), Block(BlockKind.Paragraph, Words("Its second paragraph."))]), new StudyNote("2:9–2:10", 9, [Block(BlockKind.Paragraph, Words("One whose verse isn’t here."))])],
            [new BookArticle("Gleaning", [Block(BlockKind.Paragraph, Words("An article."))])]),
    };

    private static EpubReader Open(params BookChapter[] chapters) => new(new MemoryStream(EpubWriter.Write(new ScannedBook(chapters, []), Details, place => [(byte)place.Page])));

    private static string Said(IEnumerable<BookBlock> blocks) => string.Join(" / ", blocks.Select(block => $"{block.Kind}: {string.Join("|", block.Pieces.Select(piece => $"{piece.Kind} {piece.Value}"))}"));

    [Fact]
    public void AChapterComesBackAsItWentIn()
    {
        using var book = Open(Plain);
        var read = book.Read(Assert.Single(book.Chapters));

        Assert.Equal(("Boats & Ice", "Mara Lind"), (book.Title, book.Author));
        Assert.Equal(("1", "The Long Freeze", "1. The Long Freeze"), (read.Number, read.Title, read.Name));
        Assert.Equal(Said(Plain.Blocks), Said(read.Blocks));
        var note = Assert.Single(read.Notes);
        Assert.Equal(("n1", "1"), (note.Id, note.Mark));
        Assert.Equal(Said(Plain.Notes[0].Blocks), Said(note.Blocks));
        Assert.Null(read.Scripture);
    }

    [Fact]
    public void APictureIsFoundByItsBlock()
    {
        using var book = Open(Plain);
        var read = book.Read(book.Chapters[0]);
        var picture = read.Blocks.Single(block => block.Kind == BlockKind.Picture);

        Assert.Equal([4], book.Picture(new PagePlace(picture.Page, picture.Picture!.Value)));
        Assert.Equal([3], book.Picture(read.Blocks[1].Pieces.Single(piece => piece.Kind == PieceOfText.Cut).Place!.Value));
        Assert.Null(book.Picture(new PagePlace(99, default)));
    }

    [Fact]
    public void AChapterOfTheBibleKeepsItsReferencesNotesAndArticles()
    {
        using var book = Open(new BookChapter("", "Introduction to Ruth", [Block(BlockKind.Paragraph, Words("About it."))], []) { Group = "Ruth" }, Scripture, Plain);

        Assert.Equal(["Ruth", "Ruth", ""], book.Chapters.Select(entry => entry.Group));
        Assert.Equal([null, (7, 2), null], book.Chapters.Select(entry => entry.Scripture));
        var read = book.Read(book.Chapters[1]);
        Assert.Equal("Ruth", read.Group);
        Assert.Equal(Said(Scripture.Blocks), Said(read.Blocks));
        Assert.Equal(Scripture.Scripture!.References, read.Scripture!.References);
        Assert.Equal(Scripture.Scripture.Study.Select(note => (note.Place, note.Verse, Said(note.Blocks))), read.Scripture.Study.Select(note => (note.Place, note.Verse, Said(note.Blocks))));
        var article = Assert.Single(read.Scripture.Articles);
        Assert.Equal(("Gleaning", "Paragraph: Words An article."), (article.Title, Said(article.Blocks)));
    }

    [Fact]
    public void AFileThatIsntOneOfPlatesIsRefused() => Assert.Throws<InvalidDataException>(() => new EpubReader(new MemoryStream([1, 2, 3])));
}
