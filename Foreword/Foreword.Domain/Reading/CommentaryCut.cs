using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>
/// What a commentary says about one chapter of the Bible (owner's ruling). Its sections don't always break where the
/// chapters do, so each is printed whole and once, with the chapter that holds most of its verses. One that comments verse
/// by verse is parted there instead, after the chapter's last verse.
/// </summary>
public static partial class CommentaryCut
{
    // A verse number starting over is the next chapter's only once the last one was this near its end; a numbered list isn't.
    private const int NearTheEnd = 3;

    /// <param name="covers">The books of the Bible it is about.</param>
    /// <param name="byVerse">Whether it comments verse by verse, as the Tyndales do.</param>
    public static IReadOnlyList<BookChapter> For(IEnumerable<BookChapter> commentary, IReadOnlyList<int> covers, int book, int chapter, bool byVerse)
    {
        var passages = Passages(commentary, covers);
        var found = new List<BookChapter>();
        for (var i = 0; i < passages.Count; i++)
        {
            var (passage, span) = (passages[i], passages[i].Span!);
            if (span.Book != book || chapter < span.FromChapter || chapter > span.ToChapter)
            {
                continue;
            }
            var opensOthers = i + 1 < passages.Count && Holds(span, passages[i + 1].Span!);
            if (!opensOthers && byVerse && Parted(passage) is { } parts)
            {
                if (parts.TryGetValue(chapter, out var here))
                {
                    found.Add(passage.Set(here, continued: chapter > parts.Keys.Min()));
                }
            }
            else if (chapter == (opensOthers ? span.FromChapter : MostOf(span)))
            {
                found.Add(passage.Set(passage.Blocks, continued: false));
            }
        }
        return found;
    }

    /// <summary>The sections as one chapter to set, each under its own heading, their notes kept apart.</summary>
    public static BookChapter Together(IReadOnlyList<BookChapter> parts)
    {
        BookBlock Apart(BookBlock block, int part) => block with { Pieces = [.. block.Pieces.Select(piece => piece.Kind == PieceOfText.Note ? piece with { Value = $"{part}-{piece.Value}" } : piece)] };
        return new BookChapter(parts[0].Number, parts[0].Title,
            [.. parts.SelectMany((part, i) => (i == 0 ? [] : new[] { new BookBlock(BlockKind.Section, [new TextPiece(PieceOfText.Words, part.Name)], 0) }).Concat(part.Blocks.Select(block => Apart(block, i))))],
            [.. parts.SelectMany((part, i) => part.Notes.Select(note => note with { Id = $"{i}-{note.Id}" }))]);
    }

    /// <summary>The books of the Bible its headings are about, for one whose title doesn't say. A mention or two isn't enough.</summary>
    public static IReadOnlyList<int> Covers(IEnumerable<BookChapter> commentary)
    {
        var named = commentary.SelectMany(chapter => chapter.Blocks.Where(block => block.Kind == BlockKind.Section).Select(block => block.Text).Prepend(chapter.Title))
            .Select(heading => HeadingReference.Find(heading, null, out _)).OfType<VerseSpan>().GroupBy(span => span.Book).ToDictionary(group => group.Key, group => group.Count());
        var most = named.Count == 0 ? 0 : named.Values.Max();
        return [.. named.Where(book => book.Value >= 3 && book.Value * 5 >= most).Select(book => book.Key).Order()];
    }

    /// <summary>The verse a block of a section is about, by the headings and the verse numbers before it, or null where none said.</summary>
    /// <param name="section">As <see cref="Together"/> made it.</param>
    /// <param name="block">Counted from 0, or -1 for the section's own title.</param>
    public static int? VerseAt(BookChapter section, int block, int book, int chapter)
    {
        int? Heading(string text) => HeadingReference.Find(text, book, out _) is { } span && span.Book == book && span.FromChapter <= chapter && span.ToChapter >= chapter
            ? span.FromChapter == chapter ? span.FromVerse : 1 : null;
        var verse = Heading(section.Title);
        foreach (var before in section.Blocks.Take(block + 1))
        {
            if (before.Kind == BlockKind.Section)
            {
                verse = Heading(before.Text) ?? verse;
            }
            else if (Opening().Match(before.Text) is { Success: true } match && int.Parse(match.Groups["v"].Value, CultureInfo.InvariantCulture) is var opened
                && opened > (verse ?? 0) && opened <= BibleCanon.Books[book].Verses[chapter - 1]
                && (!match.Groups["c"].Success || int.Parse(match.Groups["c"].Value, CultureInfo.InvariantCulture) == chapter))
            {
                verse = opened;
            }
        }
        return verse;
    }

    /// <summary>The chapter that holds most of a section's verses, the earlier when two hold as many.</summary>
    internal static int MostOf(VerseSpan span) => Enumerable.Range(span.FromChapter, span.ToChapter - span.FromChapter + 1).MaxBy(chapter =>
    {
        var last = chapter == span.ToChapter ? span.ToVerse : BibleCanon.Books[span.Book].Verses[chapter - 1];
        return last - (chapter == span.FromChapter ? span.FromVerse : 1) + 1;
    });

    private sealed class Section(string number, string title, IReadOnlyList<BookNote> notes)
    {
        public VerseSpan? Span { get; set; }

        public List<BookBlock> Blocks { get; } = [];

        public BookChapter Set(IReadOnlyList<BookBlock> blocks, bool continued)
        {
            var cited = blocks.SelectMany(block => block.Pieces).Where(piece => piece.Kind == PieceOfText.Note).Select(piece => piece.Value).ToHashSet();
            var name = title.Length > 0 ? title : number;
            return new BookChapter(continued || title.Length == 0 ? "" : number, continued ? $"{name}, continued" : name, blocks, [.. notes.Where(note => cited.Contains(note.Id))]);
        }
    }

    private static List<Section> Passages(IEnumerable<BookChapter> commentary, IReadOnlyList<int> covers)
    {
        var passages = new List<Section>();
        int? about = covers.Count == 1 ? covers[0] : null;
        VerseSpan? Read(string heading, out bool alone)
        {
            if (HeadingReference.Find(heading, about, out alone) is not { } span || (covers.Count > 0 && !covers.Contains(span.Book)))
            {
                return null;
            }
            about = span.Book;
            return span;
        }
        foreach (var chapter in commentary)
        {
            var open = new Section(chapter.Number, chapter.Title, chapter.Notes) { Span = Read(chapter.Title, out _) ?? Read(chapter.Number, out _) };
            if (open.Span is null && chapter.Title.Length > 0 && Only(chapter.Title) is { } whole)
            {
                about = whole; // a part of the volume that opens at the name of its next book
            }
            if (open.Span is not null)
            {
                passages.Add(open);
            }
            foreach (var block in chapter.Blocks)
            {
                var heads = block.Kind == BlockKind.Section;
                var fresh = open.Blocks.Count == 0 || open.Blocks.All(before => before.Kind == BlockKind.Section);
                // The passage on a line of its own under the heading belongs to that heading.
                if ((heads || (fresh && block.Text.Length < 60)) && Read(block.Text, out var alone) is { } span && (heads || alone))
                {
                    if (open.Span is null && fresh && alone)
                    {
                        open.Span = span;
                        passages.Add(open);
                    }
                    else if (heads)
                    {
                        open = new Section("", block.Text.ReplaceLineEndings(" "), chapter.Notes) { Span = span };
                        passages.Add(open);
                        continue;
                    }
                }
                else if (heads && open.Span is null)
                {
                    // A heading that may turn out to stand over a passage of its own.
                    open = new Section("", block.Text.ReplaceLineEndings(" "), chapter.Notes);
                    continue;
                }
                open.Blocks.Add(block);
            }
        }
        return passages;
    }

    private static int? Only(string title) => BibleBooksNamed.In(title) is [var book] ? book : null;

    private static bool Holds(VerseSpan outer, VerseSpan inner) =>
        outer != inner && outer.Book == inner.Book
        && (outer.FromChapter, outer.FromVerse).CompareTo((inner.FromChapter, inner.FromVerse)) <= 0 && (outer.ToChapter, outer.ToVerse).CompareTo((inner.ToChapter, inner.ToVerse)) >= 0;

    // The section's paragraphs by the chapter whose verses they are on, or null where the turn from one to the next can't be found.
    private static Dictionary<int, List<BookBlock>>? Parted(Section passage)
    {
        var span = passage.Span!;
        if (span.FromChapter == span.ToChapter)
        {
            return null;
        }
        var (chapter, verse) = (span.FromChapter, 0);
        var parts = new Dictionary<int, List<BookBlock>> { [chapter] = [] };
        foreach (var block in passage.Blocks)
        {
            if (block.Kind != BlockKind.Section && Opening().Match(block.Text) is { Success: true } match)
            {
                int? Number(string group) => match.Groups[group].Success ? int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture) : null;
                var (named, first) = (Number("c"), Number("v")!.Value);
                var next = named is { } said ? said > chapter && said <= span.ToChapter
                    : first < verse && verse > BibleCanon.Books[span.Book].Verses[chapter - 1] - NearTheEnd && chapter < span.ToChapter;
                if (next)
                {
                    var before = parts[chapter];
                    chapter = named ?? chapter + 1;
                    // A heading over the first of its comments goes with it.
                    var stays = before.FindLastIndex(held => held.Kind != BlockKind.Section) + 1;
                    parts[chapter] = [.. before.Skip(stays)];
                    before.RemoveRange(stays, before.Count - stays);
                    verse = 0;
                }
                if (named is null || named == chapter)
                {
                    verse = Math.Max(verse, Number("tc") is { } over && over != chapter ? BibleCanon.Books[span.Book].Verses[chapter - 1] : Number("to") ?? first);
                }
            }
            parts[chapter].Add(block);
        }
        return parts.Count > 1 ? parts : null;
    }

    [GeneratedRegex(@"^\s*(?:(?<c>\d{1,3}):)?(?<v>\d{1,3})[a-c]?(?:\s*[-–]\s*(?:(?<tc>\d{1,3}):)?(?<to>\d{1,3})[a-c]?)?(?:\.|\s|$)")]
    private static partial Regex Opening();
}
