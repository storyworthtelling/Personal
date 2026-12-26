using System.Text.RegularExpressions;
using Folio.Domain.Text;

namespace Folio.Domain.Outlines;

/// <summary>
/// The book an outline is for (board 7): the next one in a series, a book Folio already holds, or one of its
/// own. An outline can belong to a book that doesn't exist yet, so this names a place rather than a draft.
/// </summary>
/// <param name="SeriesId">The series whose bible continuity is checked against, or null.</param>
/// <param name="BookProjectId">The book Folio holds that this outlines, or null for one not written yet.</param>
public sealed record OutlineHome(Guid? SeriesId, Guid? BookProjectId, int BookNumber, string Label)
{
    public static OutlineHome OnItsOwn { get; } = new(null, null, 1, "A book of its own");

    public static OutlineHome NextInSeries(Guid seriesId, string series, int number) =>
        new(seriesId, null, number, $"{series}, book {number}");

    /// <summary>A second book after one that has no series yet. A series' id is its first book's project id.</summary>
    public static OutlineHome AfterBook(Guid projectId, string title) => new(projectId, null, 2, $"After {title}, book 2");

    public static OutlineHome ForBook(Guid projectId, Guid? seriesId, string title, int number) =>
        new(seriesId, projectId, number, title);

    /// <summary>"Outline for book 3".</summary>
    public string ForLine =>
        BookProjectId is not null ? $"Outline for {Label}"
        : SeriesId is not null ? $"Outline for book {BookNumber}"
        : "Outline for a new book";
}

/// <summary>A home and the people and places its books have established.</summary>
public sealed record OutlineHomeNames(OutlineHome Home, IReadOnlyList<string> Names);

public static class OutlineHomes
{
    // One shared name is a coincidence (two books may both visit Halvard); two are the same world.
    private const int NamesEnough = 2;
    private const int ShortestName = 4;

    /// <summary>
    /// Which home an outline belongs to, guessed on the phone at no cost: a book it is titled as, else the
    /// home most of whose people and places it names, else a book of its own. The owner can change it.
    /// </summary>
    public static OutlineHome Guess(string title, string text, IReadOnlyList<OutlineHomeNames> homes)
    {
        var titled = homes.FirstOrDefault(home => home.Home.BookProjectId is not null && Plain(home.Home.Label) == Plain(title));
        if (titled is not null)
            return titled.Home;

        var words = Regex.Matches(text, @"[\p{L}][\p{L}'’\-]*").Select(match => Bare(match.Value)).ToHashSet(StringComparer.Ordinal);
        var best = homes
            .Select(home => (home.Home, Count: home.Names.Count(name => Mentions(words, name))))
            .Where(home => home.Count >= NamesEnough)
            .OrderByDescending(home => home.Count)
            .FirstOrDefault();
        return best.Home ?? OutlineHome.OnItsOwn;
    }

    /// <summary>What Change offers: every home, then a book of its own.</summary>
    public static IReadOnlyList<OutlineHome> Choices(IReadOnlyList<OutlineHomeNames> homes) =>
        [.. homes.Select(home => home.Home), OutlineHome.OnItsOwn];

    // An outline says "Wren" where the bible says "Wren Aldous", so any capitalized word of the name will do.
    private static bool Mentions(HashSet<string> words, string name) =>
        name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part.Length >= ShortestName && char.IsUpper(part[0]))
            .Any(words.Contains);

    private static string Bare(string word) =>
        word.EndsWith("’s", StringComparison.Ordinal) || word.EndsWith("'s", StringComparison.Ordinal) ? word[..^2] : word;

    private static string Plain(string title) =>
        title.Trim().Replace('’', '\'').ToLowerInvariant();
}

/// <summary>An outline's title from its file's name, without the word "outline".</summary>
public static partial class OutlineTitle
{
    public static string From(string fileName)
    {
        var title = ManuscriptTitle.FromFileName(fileName);
        if (string.IsNullOrWhiteSpace(title))
            return "Untitled";
        var bare = Leading().Replace(Trailing().Replace(title, string.Empty), string.Empty).Trim();
        return bare.Length == 0 ? title : bare;
    }

    [GeneratedRegex(@"[\s,:–—\-_]*[\(\[]?\boutline\b(\s*v?\d+)?[\)\]]?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Trailing();

    [GeneratedRegex(@"^\s*outline\b\s*(for|of|[:–—\-,])\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Leading();
}
