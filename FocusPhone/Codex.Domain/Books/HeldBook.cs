namespace Codex.Domain.Books;

/// <summary>What a book is and where it goes on the shelves.</summary>
/// <param name="SharedSeries">Whether several authors write the series, which then has a shelf of its own.</param>
/// <param name="LastPage">The last printed page number, when the owner has said.</param>
public sealed record BookCard(
    string Title, string Author, string Genre, string Series = "", bool SharedSeries = false, int? Volume = null, int? LastPage = null,
    bool ToTablet = true)
{
    public static readonly BookCard Empty = new("", "", "");

    public bool OnSeriesShelf => SharedSeries && Series.Length > 0;
}

/// <summary>One page taken and read.</summary>
/// <param name="Id">Names its photo and its reading in the book's folder.</param>
/// <param name="Numbers">Numbers standing where a page number might.</param>
/// <param name="Crisp">How sharp its print is, or 0 when it has none to judge.</param>
/// <param name="Small">Set when its letters are too few dots tall to be read well.</param>
public sealed record HeldPage(string Id, DateTime TakenAt, IReadOnlyList<int> Numbers, double Crisp, bool Small = false);

/// <summary>A PDF in Drive a book is read from, and how far the reading has come.</summary>
/// <param name="Pages">How many pages it has, once it is on the phone.</param>
/// <param name="Done">How many of them have been read.</param>
public sealed record DriveScan(string File, string Name, int? Pages = null, int Done = 0)
{
    public bool Finished => Pages is { } all && Done >= all;
}

/// <summary>A book being scanned. It waits, whole, for as long as it takes to finish.</summary>
/// <param name="Scan">The PDF it comes from, for a book that was scanned already.</param>
public sealed record HeldBook(string Id, DateTime StartedAt, BookCard Card, IReadOnlyList<HeldPage> Pages, DriveScan? Scan = null)
{
    private const double BlurredUnder = 0.6;
    private const int EnoughToJudge = 5;

    // Kept beside the pages it was counted from: a copy of the book made with other pages counts again.
    private (IReadOnlyList<HeldPage> Pages, PageCount Count)? counted;

    public PageCount Count
    {
        get
        {
            if (counted is not { } held || !ReferenceEquals(held.Pages, Pages))
            {
                counted = held = (Pages, PageNumbers.Of(Pages.Select(page => page.Numbers).ToList()));
            }
            return held.Count;
        }
    }

    /// <summary>The highest page number reached.</summary>
    public int? Reached => Count.Numbers.Max();

    /// <summary>How many of the numbered pages are held, or simply how many pages when none has a number.</summary>
    public int Held => Reached is null ? Pages.Count : Count.Numbers.OfType<int>().Distinct().Count();

    public IReadOnlyList<HeldPage> Blurred
    {
        get
        {
            var usual = LineReader.Median(Pages.Where(page => page.Crisp > 0).Select(page => page.Crisp));
            return Pages.Count(page => page.Crisp > 0) < EnoughToJudge ? [] : Pages.Where(page => page.Crisp > 0 && page.Crisp < usual * BlurredUnder).ToList();
        }
    }

    /// <summary>Whether the last page is in and none before it is missing.</summary>
    public bool Whole => Card.LastPage is { } last && Reached >= last && Count.Missing.Count == 0;

    /// <summary>Puts a page just read where it belongs: over another, into a gap whose number it carries, or at the end.</summary>
    /// <param name="scan">What it was scanned for.</param>
    public HeldBook With(HeldPage page, PageScan? scan = null)
    {
        // One Android cut short after it was kept is read again.
        if (Pages.Any(held => held.Id == page.Id))
        {
            return this;
        }
        var pages = Pages.ToList();
        if (pages.FindIndex(held => held.Id == scan?.Over) is >= 0 and var old)
        {
            pages[old] = page;
            return this with { Pages = pages };
        }
        var at = Count.Missing.Where(page.Numbers.Contains).Select(gap => Count.Numbers.ToList().FindIndex(number => number > gap)).FirstOrDefault(-1);
        at = at >= 0 ? at : pages.FindIndex(held => held.Id == scan?.Before);
        pages.Insert(at >= 0 ? at : pages.Count, page);
        return this with { Pages = pages };
    }

    /// <summary>The page the first gap comes before, or null when none is missing.</summary>
    public string? AfterFirstGap => Count.Missing.Count > 0 && Count.Numbers.ToList().FindIndex(number => number > Count.Missing.Min()) is >= 0 and var at ? Pages[at].Id : null;

    /// <summary>Puts a removed page back in its place, leaving whatever was taken since.</summary>
    public HeldBook PutBack(HeldPage page, int at)
    {
        if (Pages.Any(held => held.Id == page.Id))
        {
            return this;
        }
        var pages = Pages.ToList();
        pages.Insert(Math.Min(at, pages.Count), page);
        return this with { Pages = pages };
    }

    public HeldBook Without(string page) => this with { Pages = Pages.Where(held => held.Id != page).ToList() };
}

public enum PageCellKind
{
    Taken,
    Missing,
    Blurred,
    Small,
    Repeated,
}

/// <summary>A place in the grid of pages.</summary>
/// <param name="Page">The page there, or null for one nobody has taken.</param>
public sealed record PageCell(PageCellKind Kind, int? Number, HeldPage? Page);

/// <summary>Every page in its order, with a place kept for each one missing.</summary>
public static class PageGrid
{
    public static IReadOnlyList<PageCell> Of(HeldBook book)
    {
        var blurred = book.Blurred.Select(page => page.Id).ToHashSet();
        var missing = new Queue<int>(book.Count.Missing.Order());
        var cells = new List<PageCell>();
        for (var i = 0; i < book.Pages.Count; i++)
        {
            var number = book.Count.Numbers[i];
            while (number is { } here && missing.TryPeek(out var gone) && gone < here)
            {
                cells.Add(new PageCell(PageCellKind.Missing, missing.Dequeue(), null));
            }
            var page = book.Pages[i];
            cells.Add(new PageCell(
                book.Count.Repeated.Contains(i) ? PageCellKind.Repeated : blurred.Contains(page.Id) ? PageCellKind.Blurred : page.Small ? PageCellKind.Small : PageCellKind.Taken, number, page));
        }
        return cells;
    }
}
