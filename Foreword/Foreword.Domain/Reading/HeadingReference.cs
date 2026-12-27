using System.Globalization;
using System.Text.RegularExpressions;
using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>
/// The passage a commentary's heading says it is about: "1 Corinthians 14:1–25", "1 CORINTHIANS 14.1–5", or "The gifts
/// (14:1–25)" where the book goes without saying.
/// </summary>
public static partial class HeadingReference
{
    private static readonly IReadOnlyList<(string Name, int Book)> Names = [.. BibleCanon.Books.Select((book, i) => (Letters(book.Name), i))
        .Append(("songofsongs", BookOf("Song of Solomon"))).Append(("psalm", BookOf("Psalms")))]; // not copy: names

    /// <param name="book">The book a heading that names none is about, or null.</param>
    /// <param name="alone">Whether the passage is all the heading says.</param>
    public static VerseSpan? Find(string heading, int? book, out bool alone)
    {
        var text = Ordinal().Replace(heading.Replace('—', '–').Replace('-', '–'), match => match.Groups[1].Value.ToUpperInvariant() switch
        {
            "I" or "FIRST" => "1 ",
            "II" or "SECOND" => "2 ",
            _ => "3 ",
        });
        foreach (Match match in Named().Matches(text))
        {
            if (BookNamed(match.Groups["book"].Value, whole: !match.Groups["v"].Success) is { } named && Span(named, match) is { } span)
            {
                alone = IsAlone(text, match);
                return span;
            }
        }
        foreach (Match match in book is null ? [] : Bare().Matches(text).AsEnumerable())
        {
            if (Span(book.Value, match) is { } span)
            {
                alone = IsAlone(text, match);
                return span;
            }
        }
        alone = false;
        return null;
    }

    /// <summary>A book of the Bible by its name or the start of it ("1 Cor."), or null.</summary>
    /// <param name="whole">Whether only the whole name will do.</param>
    private static int? BookNamed(string written, bool whole)
    {
        var name = Letters(written);
        foreach (var (full, book) in Names)
        {
            if (full == name)
            {
                return book;
            }
        }
        return whole || name.Count(char.IsLetter) < 3 ? null
            : Names.Where(known => known.Name.StartsWith(name, StringComparison.Ordinal)).Select(known => (int?)known.Book).FirstOrDefault();
    }

    private static bool IsAlone(string text, Match match) => !text.Remove(match.Index, match.Length).Any(char.IsLetterOrDigit);

    private static VerseSpan? Span(int book, Match match)
    {
        int? Number(string group) => match.Groups[group].Success ? int.Parse(match.Groups[group].Value, CultureInfo.InvariantCulture) : null;
        var lengths = BibleCanon.Books[book].Verses;
        var chapter = Number("c")!.Value;
        if (Number("v") is not { } verse)
        {
            // "1 Corinthians 13–14", or "Jude 5–7", whose one chapter goes without saying.
            var last = Number("to") ?? chapter;
            return lengths.Count == 1 ? Checked(new VerseSpan(book, 1, chapter, 1, last))
                : last > lengths.Count || last < 1 ? null : Checked(new VerseSpan(book, chapter, 1, last, lengths[last - 1]));
        }
        var (toChapter, to) = (Number("tc") ?? chapter, Number("to") ?? verse);
        // "14:26–33, 36–40" is about everything from its first verse to its last.
        foreach (Capture more in match.Groups["more"].Captures)
        {
            to = Math.Max(to, int.Parse(Digits().Matches(more.Value)[^1].Value, CultureInfo.InvariantCulture));
        }
        return Checked(new VerseSpan(book, chapter, verse, toChapter, to));
    }

    private static VerseSpan? Checked(VerseSpan span) =>
        BibleCanon.Has(span.Book, span.FromChapter, span.FromVerse) && BibleCanon.Has(span.Book, span.ToChapter, span.ToVerse)
        && (span.FromChapter < span.ToChapter || (span.FromChapter == span.ToChapter && span.FromVerse <= span.ToVerse)) ? span : null;

    private static int BookOf(string name) => BibleCanon.Books.ToList().FindIndex(book => book.Name == name);

    internal static string Letters(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    private const string Rest = @"[a-c]?(?:\s*–\s*(?:(?<tc>\d{1,3})\s*[:.]\s*)?(?<to>\d{1,3})[a-c]?(?!\d))?(?<more>\s*,\s*\d{1,3}[a-c]?(?:\s*–\s*\d{1,3}[a-c]?)?(?![\d:]))*";

    [GeneratedRegex(@"\b(I{1,3}|First|Second|Third)\s+(?=Sam|Kings|Chron|Cor|Thess|Tim|Pet|John)", RegexOptions.IgnoreCase)]
    private static partial Regex Ordinal();

    [GeneratedRegex(@"(?<![\p{L}\d])(?<book>(?:[1-3]\s*)?(?:Song of \p{L}+|\p{L}{3,}))\.?\s+(?<c>\d{1,3})(?:\s*[:.]\s*(?<v>\d{1,3}))?(?!\d)" + Rest, RegexOptions.IgnoreCase)]
    private static partial Regex Named();

    // A full stop between them would take the "3.2" of a numbered heading for a verse.
    [GeneratedRegex(@"(?<![\d.:])(?<c>\d{1,3})\s*:\s*(?<v>\d{1,3})(?!\d)" + Rest)]
    private static partial Regex Bare();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
