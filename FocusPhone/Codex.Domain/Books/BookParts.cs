namespace Codex.Domain.Books;

/// <summary>Pages read as they are asked for and let go again, for a book too long to hold whole.</summary>
/// <param name="read">Reads one page. It may be asked from any thread.</param>
public sealed class PagesAsAsked(int count, Func<int, ReadPage> read) : IReadOnlyList<ReadPage>
{
    public int Count => count;

    public ReadPage this[int index] => index >= 0 && index < count ? read(index) : throw new ArgumentOutOfRangeException(nameof(index));

    public IEnumerator<ReadPage> GetEnumerator()
    {
        for (var i = 0; i < count; i++)
        {
            yield return read(i);
        }
    }

    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// A book in the parts it is made in: a Bible one of its books at a time, so a phone never holds the whole of it, and any
/// other book all at once.
/// </summary>
internal sealed class BookParts
{
    private readonly IReadOnlyList<ReadPage> pages;
    private readonly BibleMaker.Plan? bible;

    private BookParts(IReadOnlyList<ReadPage> pages, BibleMaker.Plan? bible) => (this.pages, this.bible) = (pages, bible);

    public int Count => bible?.Parts.Count ?? 1;

    /// <param name="glances">A glance at every page, when they have been looked at already.</param>
    public static BookParts Of(IReadOnlyList<ReadPage> pages, IReadOnlyList<BibleMaker.PageGlance>? glances = null)
    {
        glances ??= pages.Select(BibleMaker.PageGlance.At).ToList();
        return new BookParts(pages, BibleMaker.IsBible(glances) ? new BibleMaker.Plan(glances) : null);
    }

    public ScannedBook Make(int at, bool asItIs) => bible?.Make(at, pages, asItIs) ?? BookMaker.Ordinary(pages, asItIs);

    /// <summary>Two parts with one key are made alike.</summary>
    /// <param name="page">What tells a page as it now stands from any other.</param>
    public string Key(int at, Func<int, string> page) => bible?.Key(bible.Parts[at], page) ?? string.Join('|', Enumerable.Range(0, pages.Count).Select(page));

    public ScannedBook Whole(bool asItIs)
    {
        var made = Enumerable.Range(0, Count).Select(at => Make(at, asItIs)).ToList();
        return new ScannedBook(made.SelectMany(part => part.Chapters).ToList(), made.SelectMany(part => part.Doubts).OrderBy(doubt => doubt.Page).ToList());
    }
}

/// <summary>What was found in a book.</summary>
/// <param name="Chapters">Those with a name.</param>
public sealed record BookContents(int Chapters = 0, int Footnotes = 0, int Endnotes = 0, int StudyNotes = 0, int Pictures = 0)
{
    public static BookContents Of(ScannedBook book)
    {
        var notes = book.Chapters.SelectMany(chapter => chapter.Notes).ToList();
        var foot = notes.Count(note => note.Id.TrimEnd([.. "0123456789"]).EndsWith('n'));
        return new BookContents(
            book.Chapters.Count(chapter => chapter.Name.Length > 0 && chapter.Blocks.Count > 0 && !(chapter == book.Chapters[^1] && chapter.Title == BookMaker.NotesAtBack)),
            foot, notes.Count - foot, book.Chapters.Sum(chapter => chapter.Scripture?.Study.Count ?? 0),
            book.Chapters.SelectMany(chapter => chapter.Blocks).Count(block => block.Kind == BlockKind.Picture));
    }

    public BookContents With(BookContents other) => new(
        Chapters + other.Chapters, Footnotes + other.Footnotes, Endnotes + other.Endnotes, StudyNotes + other.StudyNotes, Pictures + other.Pictures);
}

/// <summary>
/// What putting a book together found the last time, so once one thing is put right only the part it is in is made again.
/// It holds none of the book's text.
/// </summary>
public sealed class BookMemory
{
    private readonly Lock gate = new();
    private Dictionary<string, BibleMaker.PageGlance> glances = [];
    private Dictionary<string, (BookContents Contents, IReadOnlyList<PageDoubt> Doubts)> parts = [];

    /// <param name="page">What tells a page as it now stands from any other.</param>
    internal (BookParts Parts, BookContents Contents, IReadOnlyList<PageDoubt> Doubts) Look(IReadOnlyList<ReadPage> pages, Func<int, string> page)
    {
        lock (gate)
        {
            // Only what this look used is kept for the next.
            var keys = Enumerable.Range(0, pages.Count).Select(page).ToList();
            var glanced = keys.Select((key, i) => glances.GetValueOrDefault(key) ?? BibleMaker.PageGlance.At(pages[i])).ToList();
            glances = keys.Zip(glanced).DistinctBy(item => item.First).ToDictionary(item => item.First, item => item.Second);

            var cut = BookParts.Of(pages, glanced);
            var made = Enumerable.Range(0, cut.Count).Select(i =>
            {
                var key = cut.Key(i, at => keys[at]);
                if (!parts.TryGetValue(key, out var found))
                {
                    var part = cut.Make(i, asItIs: false);
                    found = (BookContents.Of(part), part.Doubts);
                }
                return (Key: key, Found: found);
            }).ToList();
            parts = made.ToDictionary(part => part.Key, part => part.Found);
            var contents = made.Aggregate(new BookContents(), (sum, part) => sum.With(part.Found.Contents));
            var doubts = made.SelectMany(part => part.Found.Doubts);
            return (cut, contents, doubts.OrderBy(doubt => doubt.Page).ToList());
        }
    }
}
