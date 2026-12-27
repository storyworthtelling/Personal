using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>A run of verses inside one book, both ends named. Whole chapters run from verse 1 to the chapter's last.</summary>
public sealed record VerseSpan(int Book, int FromChapter, int FromVerse, int ToChapter, int ToVerse)
{
    private IReadOnlyList<int> Lengths => BibleCanon.Books[Book].Verses;

    /// <summary>Whether it is whole chapters, start to end.</summary>
    public bool IsWholeChapters => FromVerse == 1 && ToVerse >= Lengths[ToChapter - 1];

    public int Verses
    {
        get
        {
            var count = ToVerse - FromVerse + 1;
            for (var chapter = FromChapter; chapter < ToChapter; chapter++)
            {
                count += Lengths[chapter - 1];
            }

            return count;
        }
    }

    /// <summary>The first <paramref name="verses"/> verses and what is left; no rest when it all fits.</summary>
    public (VerseSpan First, VerseSpan? After) Cut(int verses)
    {
        if (Verses <= verses)
        {
            return (this, null);
        }

        var chapter = FromChapter;
        var last = FromVerse + verses - 1;
        while (last > Lengths[chapter - 1])
        {
            last -= Lengths[chapter - 1];
            chapter++;
        }

        var rest = last == Lengths[chapter - 1] ? (Chapter: chapter + 1, Verse: 1) : (Chapter: chapter, Verse: last + 1);
        return (this with { ToChapter = chapter, ToVerse = last }, this with { FromChapter = rest.Chapter, FromVerse = rest.Verse });
    }
}

/// <summary>One passage as a plan names it: "John 1:1–18", or several runs of one book under one name ("Deuteronomy 6:4–9, 20–25").</summary>
public sealed partial record BiblePassage(IReadOnlyList<VerseSpan> Spans)
{
    public int Verses => Spans.Sum(span => span.Verses);

    public bool Equals(BiblePassage? other) => other is not null && Spans.SequenceEqual(other.Spans);

    public override int GetHashCode() => Spans.Aggregate(0, HashCode.Combine);

    /// <summary>The name to print, written one way however the plan typed it.</summary>
    public string Name
    {
        get
        {
            var book = BibleCanon.Books[Spans[0].Book];
            var single = book.Verses.Count == 1;
            var name = book.Name == "Psalms" ? "Psalm" : book.Name; // not copy: names
            var parts = new List<string>();
            var chapter = 0;
            foreach (var span in Spans)
            {
                parts.Add(Range(span, chapter, single));
                chapter = span.IsWholeChapters ? 0 : span.ToChapter;
            }

            var ranges = string.Join(", ", parts);
            return ranges.Length == 0 ? name : $"{name} {ranges}";
        }
    }

    public override string ToString() => Name;

    /// <summary>
    /// Every passage in a cell of a plan, in order, or null when any part of it isn't a passage the Bible has. A part that
    /// names no book carries on in the last one ("Psalm 119:1–88; 89–176").
    /// </summary>
    public static IReadOnlyList<BiblePassage>? Read(string written)
    {
        var passages = new List<List<VerseSpan>>();
        var afterVerses = false;
        foreach (var part in written.Replace('–', '-').Replace('—', '-').Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var numbers = part;
            var book = passages.Count == 0 ? -1 : passages[^1][^1].Book;
            if (WithBook().Match(part) is { Success: true } named)
            {
                book = FindBook(named.Groups["book"].Value);
                numbers = named.Groups["numbers"].Value.Trim();
                afterVerses = false;
                passages.Add([]);
            }

            if (book < 0 || Span(book, numbers, afterVerses ? passages[^1][^1].ToChapter : 0) is not { } span)
            {
                return null;
            }

            passages[^1].Add(span);
            afterVerses = !span.IsWholeChapters || afterVerses || numbers.Contains(':', StringComparison.Ordinal);
        }

        return passages.Count == 0 ? null : [.. passages.Select(spans => new BiblePassage(spans))];
    }

    private static string Range(VerseSpan span, int chapterSoFar, bool single)
    {
        var culture = CultureInfo.InvariantCulture;
        if (span.IsWholeChapters)
        {
            return single ? string.Empty
                : span.FromChapter == span.ToChapter ? span.FromChapter.ToString(culture)
                : string.Create(culture, $"{span.FromChapter}–{span.ToChapter}");
        }

        var from = single || span.FromChapter == chapterSoFar
            ? span.FromVerse.ToString(culture)
            : string.Create(culture, $"{span.FromChapter}:{span.FromVerse}");
        return span.FromChapter != span.ToChapter ? string.Create(culture, $"{from}–{span.ToChapter}:{span.ToVerse}")
            : span.FromVerse == span.ToVerse ? from
            : string.Create(culture, $"{from}–{span.ToVerse}");
    }

    private static VerseSpan? Span(int book, string numbers, int chapterSoFar)
    {
        var lengths = BibleCanon.Books[book].Verses;
        if (numbers.Length == 0)
        {
            return lengths.Count == 1 ? new VerseSpan(book, 1, 1, 1, lengths[0]) : null;
        }

        if (Numbers().Match(numbers) is not { Success: true } match)
        {
            return null;
        }

        int? Number(string group) =>
            match.Groups[group].Success ? int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture) : null;
        var (a, b, c, d) = (Number("a")!.Value, Number("b"), Number("c"), Number("d"));

        // "Jude 5" and the "20–25" after "6:4–9" are verses; any other bare number is a chapter.
        if (b is null && (lengths.Count == 1 || chapterSoFar > 0))
        {
            var chapter = chapterSoFar > 0 ? chapterSoFar : 1;
            return d is null ? Checked(new VerseSpan(book, chapter, a, chapter, c ?? a)) : Checked(new VerseSpan(book, chapter, a, c!.Value, d.Value));
        }

        if (b is null)
        {
            var last = c ?? a;
            return d is not null || last < 1 || last > lengths.Count ? null : Checked(new VerseSpan(book, a, 1, last, lengths[last - 1]));
        }

        return Checked(d is null ? new VerseSpan(book, a, b.Value, a, c ?? b.Value) : new VerseSpan(book, a, b.Value, c!.Value, d.Value));
    }

    private static VerseSpan? Checked(VerseSpan span) =>
        BibleCanon.Has(span.Book, span.FromChapter, span.FromVerse) && BibleCanon.Has(span.Book, span.ToChapter, span.ToVerse)
        && (span.FromChapter < span.ToChapter || (span.FromChapter == span.ToChapter && span.FromVerse <= span.ToVerse))
            ? span
            : null;

    private static int FindBook(string written)
    {
        var name = Plain(written);
        name = name switch { "songofsongs" => "songofsolomon", "psalm" => "psalms", _ => name }; // not copy: names
        if (name.Length < 3)
        {
            return -1;
        }

        for (var exact = 1; exact >= 0; exact--)
        {
            for (var i = 0; i < BibleCanon.Books.Count; i++)
            {
                var book = Plain(BibleCanon.Books[i].Name);
                if (exact == 1 ? book == name : book.StartsWith(name, StringComparison.Ordinal))
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static string Plain(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    [GeneratedRegex(@"^(?<book>(?:[1-3]\s*)?\p{L}[\p{L}. ]*?)(?:\s*(?<numbers>\d.*))?$")]
    private static partial Regex WithBook();

    [GeneratedRegex(@"^(?<a>\d{1,3})[a-c]?(?:\s*:\s*(?<b>\d{1,3})[a-c]?)?(?:\s*-\s*(?<c>\d{1,3})[a-c]?(?:\s*:\s*(?<d>\d{1,3})[a-c]?)?)?$")]
    private static partial Regex Numbers();
}
