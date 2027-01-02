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

    public const string FromTheScanner = "Scanning opens the same scanner as your documents. Hold the book however suits you; it finds the page, takes it and straightens it.";

    public const string StaysInDrive = "The file in Drive stays where it is.";

    public const string FirstPages = "Reading the first pages…";

    public const string ReadFromFirst = "Read from the first pages";

    /// <summary>The line between two runs of the scanner.</summary>
    public static string Next(HeldBook book) => book.Reached is { } reached ? $"Next is page {Number(reached + 1)}." : "";

    public static string ComesBack(int mostInARun) =>
        $"The scanner takes up to {Quantities.Count(mostInARun, "page")} at a time, then comes back here. Stop whenever you like.";

    /// <summary>What is happening to pages that wait to be read.</summary>
    public static string StillReading(int waiting) => $"Reading {Quantities.Count(waiting, "page")}…";

    /// <summary>How a finished scan is coming on.</summary>
    /// <param name="coming">How much of the file is here, of how much, and whether the connection is down.</param>
    public static string Reading(DriveScan scan, (long Done, long Total, bool Waiting)? coming = null) => scan.Pages is not { } all
        ? OnItsWay("Bringing the scan from Drive", coming?.Done ?? 0, coming?.Total ?? 0, coming?.Waiting ?? false)
        : $"Reading page {Number(Math.Min(scan.Done + 1, all))} of {Number(all)}";

    /// <summary>How far a large file has come either way.</summary>
    /// <param name="total">0 until Drive has said how much there is.</param>
    public static string OnItsWay(string doing, long done, long total, bool waiting) =>
        (total > 0, waiting) switch
        {
            (true, false) => $"{doing}: {Quantities.Size(done)} of {Quantities.Size(total)}",
            (true, true) => $"The connection dropped at {Quantities.Size(done)} of {Quantities.Size(total)}. Trying again…",
            (false, true) => "Waiting for a connection to Drive…",
            _ => $"{doing}…",
        };

    public const string AtNoCost = "The phone reads each page itself, at no cost.";

    public const string Meanwhile = "You can use Plate for other things meanwhile. If you close it, reading picks up where it stopped.";

    public const string NotOpened = "That PDF can’t be opened. It may be damaged or locked with a password.";

    public const string NotReading = "Plate can’t read these pages. Try again, or start over with another scan.";

    public const string CardNotRead = "Plate couldn’t tell what this book is. Tap a line to fill it in.";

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
                $"Scan {(missing.Count == 1 ? "it" : "them")} and Plate puts {(missing.Count == 1 ? "it in its" : "them in their")} place."));
        }
        var blurred = book.Blurred;
        if (blurred.Count > 0)
        {
            troubles.Add(($"{Named(Numbers(book, blurred), blurred.Count)} {(blurred.Count == 1 ? "is" : "are")} blurred.", HoldAPage));
        }
        var small = book.Pages.Where(page => page.Small).ToList();
        if (small.Count > 0)
        {
            troubles.Add(($"The print on {Named(Numbers(book, small), small.Count).ToLowerInvariant()} is too small to read well.", "Scan closer, so the page fills the picture."));
        }
        var repeated = book.Count.Repeated.Select(at => book.Pages[at]).ToList();
        if (repeated.Count > 0)
        {
            troubles.Add(($"{Named(Numbers(book, repeated), repeated.Count)} {(repeated.Count == 1 ? "is" : "are")} here twice.", HoldAPage));
        }
        return troubles;
    }

    public const string HoldAPage = "Hold a page to scan it again or remove it.";

    /// <summary>The primary button while pages are missing: "Scan 88 and 89".</summary>
    public static string ScanMissing(HeldBook book) =>
        book.Count.Missing.Count <= MostNamed ? $"Scan {Joined(book.Count.Missing)}" : "Scan what’s missing";

    /// <summary>A page in the grid, for a screen reader.</summary>
    public static string Cell(PageCell cell)
    {
        var name = cell.Number is { } number ? $"Page {Number(number)}" : "A page with no number";
        return cell.Kind switch
        {
            PageCellKind.Missing => $"{name}, missing",
            PageCellKind.Blurred => $"{name}, blurred",
            PageCellKind.Small => $"{name}, print too small",
            PageCellKind.Repeated => $"{name}, here twice",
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
