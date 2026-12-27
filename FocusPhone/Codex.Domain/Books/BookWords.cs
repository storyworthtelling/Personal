using System.Globalization;
using Storyworthtelling.Time;

namespace Codex.Domain.Books;

/// <summary>The words of the approved book scanning boards, 1 to 5.</summary>
public static class BookWords
{
    private const int MostNamed = 2;

    public const string Unknown = "Not known";

    /// <summary>"214 of 312 pages", or how many so far when nobody has said where the book ends.</summary>
    public static string Progress(HeldBook book) => book.Card.LastPage is { } last && book.Reached is not null
        ? $"{Quantities.Number(book.Held)} of {Quantities.Count(last, "page")}"
        : Quantities.Count(book.Held, "page");

    public static string CarryOn(HeldBook book) =>
        book.Whole ? "Every page is here"
        : book.Reached is { } reached ? $"Carry on from page {Number(reached + 1)}" : "Carry on";

    /// <summary>What the viewfinder's line says while nothing needs saying.</summary>
    public static string Way(TakingWay way) => way switch
    {
        TakingWay.HandsFree => "Turn the page and lift your hand away. Plate takes both pages once the book is still, and clicks.",
        TakingWay.TwoPages => "Hold the phone flat above the book and tap Take.",
        _ => "Hold the phone flat above one page and tap Take. Best for tiny print.",
    };

    public const string MoveCloser = "The letters are too small to read. Move closer, or take one page at a time.";

    public const string NoPages = "Plate can’t find a page in the picture. Fit the whole book in, on something darker than its paper.";

    public const string NotRead = "That picture couldn’t be read. Take it again.";

    public const string CardNotRead = "Plate couldn’t tell what this book is. Tap a line to fill it in.";

    public const string Reading = "Reading…";

    /// <summary>The slip when a photo held only pages Plate has.</summary>
    public const string Already = "Already taken";

    /// <summary>The slip over the picture once pages are read.</summary>
    /// <param name="numbers">Their printed numbers, null for one that has none.</param>
    public static string Taken(IReadOnlyList<int?> numbers) => numbers.OfType<int>().Any()
        ? $"Taken · {Joined(numbers.OfType<int>().ToList())}"
        : $"Taken · {Quantities.Count(numbers.Count, "page")}";

    /// <summary>The line under the grid's heading.</summary>
    public static string Pages(HeldBook book)
    {
        var missing = book.Count.Missing.Count;
        return missing == 0 ? Progress(book) : $"{Progress(book)} · {Quantities.Number(missing)} {(missing == 1 ? "is" : "are")} missing";
    }

    /// <summary>What is wrong with the pages so far, the worst first. Empty when nothing is.</summary>
    public static IReadOnlyList<(string Headline, string Detail)> Troubles(HeldBook book)
    {
        var troubles = new List<(string, string)>();
        var missing = book.Count.Missing;
        if (missing.Count > 0)
        {
            troubles.Add(($"{Named(missing)} {(missing.Count == 1 ? "is" : "are")} missing.",
                missing.Count % 2 == 0 ? "Two leaves probably turned together." : "Turn back and take it again."));
        }
        var blurred = book.Blurred;
        if (blurred.Count > 0)
        {
            troubles.Add(($"{Named(Numbers(book, blurred), blurred.Count)} {(blurred.Count == 1 ? "is" : "are")} blurred.", HoldAPage));
        }
        var repeated = book.Count.Repeated.Select(at => book.Pages[at]).ToList();
        if (repeated.Count > 0)
        {
            troubles.Add(($"{Named(Numbers(book, repeated), repeated.Count)} {(repeated.Count == 1 ? "was" : "were")} taken twice.", HoldAPage));
        }
        return troubles;
    }

    public const string HoldAPage = "Hold a page to take it again or remove it.";

    /// <summary>The primary button while pages are missing: "Take 88 and 89".</summary>
    public static string TakeMissing(HeldBook book) =>
        book.Count.Missing.Count <= MostNamed ? $"Take {Joined(book.Count.Missing)}" : "Take what’s missing";

    /// <summary>What the viewfinder asks for while a page is being retaken or gaps filled.</summary>
    public static string Wanted(HeldBook book) =>
        book.Retaking is { } page && book.Pages.ToList().FindIndex(held => held.Id == page) is >= 0 and var at
            ? $"Take {(book.Count.Numbers[at] is { } number ? $"page {Number(number)}" : "that page")} again."
            : $"Turn to {Named(book.Count.Missing).ToLowerInvariant()}. Plate puts {(book.Count.Missing.Count == 1 ? "it where it belongs" : "them where they belong")}.";

    /// <summary>A page in the grid, for a screen reader.</summary>
    public static string Cell(PageCell cell)
    {
        var name = cell.Number is { } number ? $"Page {Number(number)}" : "A page with no number";
        return cell.Kind switch
        {
            PageCellKind.Missing => $"{name}, missing",
            PageCellKind.Blurred => $"{name}, blurred",
            PageCellKind.Repeated => $"{name}, taken twice",
            _ => name,
        };
    }

    /// <summary>The shelf line: "The Saltmarsh Books, a series", or the author filed by last name.</summary>
    public static string Shelf(BookCard card) =>
        card.OnSeriesShelf ? $"{card.Series}, a series" : card.Author.Length > 0 ? Filed(card.Author) : Unknown;

    /// <summary>An author as a shelf files them: "Lind, Mara". A name already turned round, or of several people, is left.</summary>
    public static string Filed(string author)
    {
        var words = author.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length < 2 || author.Contains(',') || words.Contains("and") || author.Contains('&')
            ? author : $"{words[^1]}, {string.Join(' ', words[..^1])}";
    }

    private static List<int> Numbers(HeldBook book, IReadOnlyList<HeldPage> pages) =>
        pages.Select(page => book.Count.Numbers[book.Pages.ToList().IndexOf(page)]).OfType<int>().Distinct().Order().ToList();

    private static string Named(IReadOnlyList<int> numbers, int? count = null)
    {
        var all = count ?? numbers.Count;
        return numbers.Count < all || all > MostNamed * 2 || all == 0 ? Quantities.Count(all, "page")
            : all == 1 ? $"Page {Joined(numbers)}" : $"Pages {Joined(numbers)}";
    }

    private static string Joined(IReadOnlyList<int> numbers) => numbers.Count == 1
        ? Number(numbers[0])
        : $"{string.Join(", ", numbers.SkipLast(1).Select(Number))} and {Number(numbers[^1])}";

    // As the book prints it, so page 1402 has no comma.
    private static string Number(int page) => page.ToString(CultureInfo.InvariantCulture);
}
