using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

public readonly record struct PenPoint(float X, float Y);

/// <summary>One stroke of the pen, in points.</summary>
public sealed record PenStroke(IReadOnlyList<PenPoint> Points, float Width, uint Color, bool IsHighlighter);

/// <summary>What was written on one page of a document, in points from its top left.</summary>
/// <param name="Page">Counted from 0.</param>
public sealed record PenPage(int Page, IReadOnlyList<PenStroke> Strokes);

/// <summary>What a page is out of.</summary>
public enum PenKind
{
    /// <summary>The plan's passages, printed once in another translation.</summary>
    Plan,

    /// <summary>The scanned Bible.</summary>
    Bible,
    Commentary,

    /// <summary>The Hebrew and the Greek, which print again every day until the chapter is translated.</summary>
    Interlinear,
}

/// <summary>
/// Something the owner wrote on the reading pages, kept as pen strokes (owner's ruling). Nothing reads it: it is found again
/// by the word it was written at. It says nothing about itself, so it can't end up in a log or a prompt.
/// </summary>
/// <param name="Source">The scanned book's title; empty for the plan's passages.</param>
/// <param name="Part">Which of the pages' chapters, counted from the last: a book of the Bible opens with an introduction.</param>
/// <param name="At">The word it is on, or the first word of the line it is beside.</param>
/// <param name="OnText">Whether it is a mark on the words, such as an underline, and not writing beside them. Its strokes are then from the word's left and the line's baseline, else from its own top left.</param>
/// <param name="Place">"1 Corinthians 14:7", "McKnight on 14:26".</param>
public sealed record PenNote(
    string Id, DateOnly Date, PenKind Kind, string Source, int Book, int Chapter, int Part, WordPlace At, bool OnText, string Place, IReadOnlyList<PenStroke> Strokes)
{
    public const string Withheld = "[a note, withheld]"; // not copy: what a log would say

    public override string ToString() => Withheld;

    /// <summary>The ones that print on a scanned book's pages about a chapter. What was written on the plan's passages goes beside the same verses of the Bible.</summary>
    public static IReadOnlyList<PenNote> For(IEnumerable<PenNote> notes, PenKind kind, string source, int book, int chapter) =>
        [.. notes.Where(note => note.Book == book && note.Chapter == chapter && (note.Kind == kind
                ? note.Source == source || (kind == PenKind.Bible && !note.OnText)
                : kind == PenKind.Bible && note.Kind == PenKind.Plan && !note.OnText))
            .OrderBy(note => note.Date)];
}

/// <summary>A word on a printed line, across the page in points.</summary>
public sealed record PrintedWord(float Left, float Right, int Verse, int Nth);

/// <summary>A printed line, in points: where it was, and what part of the Bible or of a book it was.</summary>
/// <param name="Right">Where its text's room ends; further across is the margin.</param>
/// <param name="At">Its first word's place, or the last there was before it.</param>
public sealed record PrintedLine(
    float Top, float Height, float Baseline, float Right, int Book, int Chapter, int Part, WordPlace At, string Place, IReadOnlyList<PrintedWord> Words);

/// <param name="Page">Counted from 0.</param>
public sealed record PrintedPage(int Page, PenKind Kind, string Source, IReadOnlyList<PrintedLine> Lines)
{
    /// <summary>The lines left for the owner's translation, a block to a verse.</summary>
    public IReadOnlyList<PrintedBlock> Blocks { get; init; } = [];
}

/// <summary>Where a verse's translation is written, in points.</summary>
public sealed record PrintedBlock(int Book, int Chapter, int Verse, float Left, float Top, float Right, float Bottom)
{
    public bool Holds(PenPoint point) => point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;
}

/// <summary>Where every line of a morning's readings was printed, kept until its pages are read back. It holds no words.</summary>
/// <param name="PageCount">How many pages the whole document had.</param>
public sealed record PrintedReading(DateOnly Date, int PageCount, IReadOnlyList<PrintedPage> Pages);

/// <summary>The words a note's place is said in.</summary>
public static class PenPlaces
{
    /// <summary>"1 Corinthians 14:7", or the chapter where no verse had opened.</summary>
    public static string Verse(int book, int chapter, int verse) => verse > 0 ? $"{Prefix(BibleCanon.Books[book].Name + " ", book, chapter)}{verse}" : BibleCanon.Books[book].Chapter(chapter);

    /// <summary>"Notes on 14:2–5".</summary>
    public static string StudyNote(string near) => $"Notes on {near}";

    /// <summary>"McKnight on 14:26".</summary>
    public static string Commentary(string label, int book, int chapter, int? verse) =>
        verse is { } known ? $"{label} on {Prefix("", book, chapter)}{known}" : $"{label} on chapter {chapter}";

    // Jude has no chapters to speak of.
    private static string Prefix(string name, int book, int chapter) => BibleCanon.Books[book].Verses.Count == 1 ? name : $"{name}{chapter}:";
}
