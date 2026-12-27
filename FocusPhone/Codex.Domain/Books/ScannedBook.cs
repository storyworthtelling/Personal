namespace Codex.Domain.Books;

public enum PieceOfText
{
    Words,

    /// <summary>The place a note is cited; the value is the note's id.</summary>
    Note,

    /// <summary>A verse number.</summary>
    Verse,

    /// <summary>A line that ends where the book ended it, as in a poem.</summary>
    LineEnd,

    /// <summary>A word nobody could read, shown as the page has it; the value is the phone's best guess.</summary>
    Cut,
}

/// <param name="Place">Where a <see cref="PieceOfText.Cut"/> stands on its page.</param>
public readonly record struct TextPiece(PieceOfText Kind, string Value, PagePlace? Place = null);

/// <param name="Page">The page, by its place among the pages taken.</param>
public readonly record struct PagePlace(int Page, Box Box);

public enum BlockKind
{
    Paragraph,
    Poem,
    Quotation,
    Section,
    Break,
    Picture,
}

/// <summary>A paragraph, a heading, or a picture cut from its page.</summary>
/// <param name="Page">The page it starts on, by its place among the pages taken.</param>
/// <param name="Picture">Where the picture stands on that page.</param>
public sealed record BookBlock(BlockKind Kind, IReadOnlyList<TextPiece> Pieces, int Page, Box? Picture = null)
{
    public string Text => string.Concat(Pieces.Select(piece => piece.Kind switch
    {
        PieceOfText.Words or PieceOfText.Cut => piece.Value,
        PieceOfText.LineEnd => "\n",
        _ => "",
    }));
}

/// <summary>A footnote or an endnote, with the mark the book printed for it.</summary>
public sealed record BookNote(string Id, string Mark, IReadOnlyList<BookBlock> Blocks, int Page)
{
    public string Text => string.Join('\n', Blocks.Select(block => block.Text));
}

/// <summary>One of a study Bible's notes, under the verse it is about.</summary>
/// <param name="Place">The verse or verses as printed, "17:22" or "1:3–2:5"; empty for one whose opening is on a page not taken.</param>
/// <param name="Verse">The first of them.</param>
public sealed record StudyNote(string Place, int Verse, IReadOnlyList<BookBlock> Blocks);

/// <summary>What the reference column gives beside one verse.</summary>
public sealed record VerseReferences(int Verse, string Text);

/// <summary>An article or a map that broke into the text, kept whole for the end of the chapter it broke into.</summary>
public sealed record BookArticle(string Title, IReadOnlyList<BookBlock> Blocks);

/// <summary>What a chapter of the Bible has besides its text.</summary>
/// <param name="Book">The book, by its place in <see cref="BibleCanon.Books"/>.</param>
/// <param name="Study">The notes, in the order of their verses.</param>
public sealed record ScriptureChapter(int Book, int Chapter, IReadOnlyList<VerseReferences> References, IReadOnlyList<StudyNote> Study, IReadOnlyList<BookArticle> Articles);

/// <param name="Number">What stands over the title, such as "7" or "Chapter Seven"; empty when there is nothing.</param>
public sealed record BookChapter(string Number, string Title, IReadOnlyList<BookBlock> Blocks, IReadOnlyList<BookNote> Notes)
{
    /// <summary>The book of the Bible it belongs to, or empty.</summary>
    public string Group { get; init; } = "";

    /// <summary>Set for a chapter of the Bible.</summary>
    public ScriptureChapter? Scripture { get; init; }

    public string Name => Number.Length == 0 ? Title : Title.Length == 0 ? Number : $"{Number}. {Title}";
}

public enum DoubtKind
{
    /// <summary>A note whose number stands nowhere in the text.</summary>
    NoteWithoutPlace,

    /// <summary>A number in the text whose note can't be found.</summary>
    PlaceWithoutNote,

    /// <summary>A word the phone wasn't sure of, and that the book doesn't use elsewhere.</summary>
    Word,

    /// <summary>A verse whose number wasn't found, by its number.</summary>
    VerseWithoutPlace,

    /// <summary>A page with hardly any words and no picture.</summary>
    Blank,
}

/// <summary>Something on a page that wants a second look.</summary>
/// <param name="Subject">The word or the note's mark in question.</param>
/// <param name="Words">The words around it.</param>
/// <param name="Where">The word in question, or the first of the note's; a blank page has none.</param>
/// <param name="LookOn">The pages that could settle it, <paramref name="Page"/> among them only when it could.</param>
public sealed record PageDoubt(int Page, DoubtKind Kind, string Subject, string Words, Box Where, IReadOnlyList<int> LookOn);

/// <summary>A printed book turned back into text.</summary>
public sealed record ScannedBook(IReadOnlyList<BookChapter> Chapters, IReadOnlyList<PageDoubt> Doubts);
