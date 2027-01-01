using System.Globalization;
using System.Text.RegularExpressions;

namespace Foreword.Domain.Reading;

/// <summary>What a book in the Library is, read from its name and its shelf (<see cref="Codex.Domain.Books.LibraryShelf"/>).</summary>
/// <param name="Kind">Null when it is no commentary.</param>
public sealed partial record LibraryName(string Title, string Author, CommentaryKind? Kind, bool IsBible, IReadOnlyList<int> Covers)
{
    private const string Between = " · ";

    /// <param name="shelf">A series several authors share, or an author as "Morris, Leon".</param>
    public static LibraryName Of(string name, string genre, string shelf)
    {
        var parts = name.Split(Between, StringSplitOptions.TrimEntries).ToList();
        if (parts.Count > 1 && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            parts.RemoveAt(0); // its number in the series
        }
        var author = parts.Count > 1 ? parts[^1] : shelf.Split(", ") is [var last, var first] ? $"{first} {last}" : "";
        var title = parts.Count > 1 ? string.Join(Between, parts.SkipLast(1)) : parts[0];
        var covers = BibleBooksNamed.In(title);
        var kind = KindOf($"{title} {author} {shelf}", $"{title} {genre} {shelf}", covers);
        // Robert Alter's Hebrew Bible comes whole or in parts under titles of their own.
        if ($"{author} {shelf}".Contains("Alter", StringComparison.Ordinal) && (covers.Count > 0 || Alters().IsMatch(title)))
        {
            return new LibraryName(title, author, CommentaryKind.Alter, IsBible: false, covers);
        }

        return new LibraryName(title, author, kind, kind is null && title.Contains("Bible", StringComparison.OrdinalIgnoreCase), covers);
    }

    // A novel called Ruth is only taken for a commentary on a shelf that says what it is about, and these authors and
    // publishers have written other books besides.
    private static CommentaryKind? KindOf(string named, string shelved, IReadOnlyList<int> covers)
    {
        bool Says(string words) => named.Contains(words, StringComparison.OrdinalIgnoreCase);
        var comments = shelved.Contains("commentar", StringComparison.OrdinalIgnoreCase);
        return Says("Tyndale") && (covers.Count > 0 || comments) ? CommentaryKind.Tyndale
            : Says("Everyday Bible Study") || (Says("McKnight") && covers.Count > 0) ? CommentaryKind.McKnight
            : Says("Testament for Everyone") || ((Wright().IsMatch(named) || Says("for Everyone")) && covers.Count > 0) ? CommentaryKind.Wright
            : comments || (covers.Count > 0 && Religious().IsMatch(shelved)) ? CommentaryKind.Other
            : null;
    }

    [GeneratedRegex(@"\b(?:Hebrew Bible|Five Books of Moses|Torah|Prophets|Writings)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Alters();

    // not copy: how his name is printed on the series
    [GeneratedRegex(@"\b(?:N\.?\s?T\.?|Tom) Wright\b", RegexOptions.IgnoreCase)]
    private static partial Regex Wright();

    [GeneratedRegex(@"\b(?:bibl|biblical|theolog|christian|religio|faith)", RegexOptions.IgnoreCase)]
    private static partial Regex Religious();
}

/// <summary>When a book was written, from its copyright page.</summary>
public static partial class CopyrightPage
{
    /// <summary>The earliest year it names after a word that dates the book, or null.</summary>
    public static int? Year(string text)
    {
        var years = Dated().Matches(text).SelectMany(match => match.Groups["year"].Captures).Select(year => int.Parse(year.Value, CultureInfo.InvariantCulture)).ToList();
        return years.Count == 0 ? null : years.Min();
    }

    [GeneratedRegex(@"(?:©|\bcopyright\b|\bfirst (?:published|edition|printed)\b)(?:[^0-9]{0,60}(?<year>(?:18|19|20)\d\d)\b){1,3}", RegexOptions.IgnoreCase)]
    private static partial Regex Dated();
}
