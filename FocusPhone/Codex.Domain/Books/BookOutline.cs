using System.Globalization;
using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>One chapter by its names alone.</summary>
/// <param name="Group">The book of the Bible it belongs to, or empty.</param>
/// <param name="Chapter">Its number in that book, or null for anything else, an introduction among them.</param>
public sealed record OutlineEntry(string Name, string Number, string Group, int? Chapter);

/// <summary>What a book holds, noted down as its chapters go by, so the tablet's contents and tabs can be drawn before them.</summary>
public sealed class BookOutline
{
    private readonly List<OutlineEntry> entries = [];

    public IReadOnlyList<OutlineEntry> Entries => entries;

    public static BookOutline Of(IEnumerable<BookChapter> book)
    {
        var outline = new BookOutline();
        foreach (var chapter in book)
        {
            outline.Note(chapter);
        }
        return outline;
    }

    /// <summary>The same chapters, each noted as it passes.</summary>
    public IEnumerable<BookChapter> Noting(IEnumerable<BookChapter> book)
    {
        entries.Clear();
        foreach (var chapter in book)
        {
            Note(chapter);
            yield return chapter;
        }
    }

    /// <summary>Whether a chapter has anything to show. One that hasn't is in neither copy of the book.</summary>
    public static bool Shows(BookChapter chapter) => chapter.Name.Length > 0 || chapter.Blocks.Count > 0;

    private void Note(BookChapter chapter)
    {
        if (Shows(chapter))
        {
            entries.Add(new OutlineEntry(chapter.Name, chapter.Number, chapter.Group, chapter.Scripture?.Chapter));
        }
    }
}

/// <param name="Entry">The chapter it opens at, or null for the contents.</param>
/// <param name="IsBook">Whether it opens a book of the Bible at its own list of chapters.</param>
public sealed record BookTab(string Label, int? Entry, bool IsBook = false);

/// <summary>
/// The tabs down the edge of a book's tablet copy. A Bible has its books, the one being read, and what follows the last of
/// them, such as maps (approved board 12). Any other book has its parts where it is printed in parts, otherwise its chapters
/// in a few even stretches.
/// </summary>
public static partial class BookTabs
{
    /// <summary>As many tabs as the edge of the page has room for, the contents among them.</summary>
    public const int Most = 7;

    private const int AfterTheBooks = 4;

    /// <param name="at">The chapter being read, or null on the contents themselves.</param>
    /// <returns>The tabs, and which of them is open, or -1.</returns>
    public static (IReadOnlyList<BookTab> Tabs, int Open) For(IReadOnlyList<OutlineEntry> book, int? at)
    {
        var last = Enumerable.Range(0, book.Count).LastOrDefault(i => book[i].Group.Length > 0, -1);
        return last >= 0 ? Bible(book, last, at) : Plain(book, at);
    }

    private static (IReadOnlyList<BookTab>, int) Bible(IReadOnlyList<OutlineEntry> book, int last, int? at)
    {
        var tabs = new List<BookTab> { new("Books", null) };
        var open = at is null ? 0 : -1;
        if (at is { } reading && book[reading].Group is { Length: > 0 } group)
        {
            open = tabs.Count;
            tabs.Add(new BookTab(group, First(book, group), IsBook: true));
        }
        foreach (var after in Enumerable.Range(last + 1, book.Count - last - 1).Where(i => book[i].Name.Length > 0).Take(AfterTheBooks))
        {
            open = after == at ? tabs.Count : open;
            tabs.Add(new BookTab(book[after].Name, after));
        }
        return (tabs, open);
    }

    /// <summary>Where a book of the Bible begins.</summary>
    public static int First(IReadOnlyList<OutlineEntry> book, string group) => Enumerable.Range(0, book.Count).First(i => book[i].Group == group);

    private static (IReadOnlyList<BookTab>, int) Plain(IReadOnlyList<OutlineEntry> book, int? at)
    {
        var back = book.Count > 1 && book[^1].Name == BookMaker.NotesAtBack ? 1 : 0;
        var count = book.Count - back;
        var room = Most - 1 - back;
        var parts = Enumerable.Range(0, count).Where(i => APart().IsMatch(book[i].Name)).ToList();
        var starts = parts.Count > 1 && parts.Count <= room ? parts
            : Enumerable.Range(0, Math.Min(count, room)).Select(i => i * count / Math.Min(count, room)).ToList();

        var tabs = new List<BookTab> { new("Contents", null) };
        tabs.AddRange(starts.Select((start, i) => new BookTab(
            ReferenceEquals(starts, parts) ? APart().Match(book[start].Name).Value : Stretch(book, start, (i + 1 < starts.Count ? starts[i + 1] : count) - 1), start)));
        if (back > 0)
        {
            tabs.Add(new BookTab(BookMaker.NotesAtBack, count));
        }
        return (tabs, at is { } reading ? tabs.FindLastIndex(tab => tab.Entry <= reading) : 0);
    }

    // "7 to 12" where the book numbers its chapters, otherwise the first one's name.
    private static string Stretch(IReadOnlyList<OutlineEntry> book, int from, int to)
    {
        var numbers = Enumerable.Range(from, to - from + 1).Select(i => Digits().Match(book[i].Number)).Where(match => match.Success)
            .Select(match => int.Parse(match.Value, CultureInfo.InvariantCulture)).ToList();
        return numbers.Count == 0 ? book[from].Name.Length > 0 ? book[from].Name : "Text"
            : numbers.Count == 1 ? $"Chapter {numbers[0]}"
            : $"{numbers[0]} to {numbers[^1]}";
    }

    [GeneratedRegex(@"^part\s+(\d+|[ivxlc]+|one|two|three|four|five|six|seven|eight|nine|ten)\b", RegexOptions.IgnoreCase)]
    private static partial Regex APart();

    [GeneratedRegex(@"\d{1,4}")]
    private static partial Regex Digits();
}
