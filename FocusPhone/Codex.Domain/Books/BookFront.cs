namespace Codex.Domain.Books;

/// <summary>Tells the first pages of a book apart.</summary>
public static class BookFront
{
    /// <summary>How many pages say what a book is: the cover, the half title, the title page and the back of it.</summary>
    public const int Pages = 4;

    private const int MostWordsOnACover = 60;
    private const double MostlyPicture = 0.35;

    /// <summary>Whether the first page scanned is the cover, which is kept as the book's picture and not among its pages.</summary>
    public static bool IsCover(ReadPage first) =>
        first.Lines.Sum(line => line.Words.Count) < MostWordsOnACover
        || first.Pictures.Sum(picture => picture.Width * picture.Height) > first.Width * first.Height * MostlyPicture;

    /// <summary>Which of the first pages is the title page: the one with the title on it that says most, or -1.</summary>
    public static int TitlePage(IReadOnlyList<ReadPage> pages, string title)
    {
        static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
        var wanted = Letters(title);
        var with = wanted.Length == 0 ? [] : Enumerable.Range(0, pages.Count)
            .Where(at => Letters(string.Concat(pages[at].Lines.OrderBy(line => line.Foot).Select(line => line.Text))).Contains(wanted)
                && Words(pages[at]) < MostWordsOnACover).ToList();
        return with.Count == 0 ? -1 : with.MaxBy(at => Words(pages[at]));
    }

    private static int Words(ReadPage page) => page.Lines.Sum(line => line.Words.Count);
}
