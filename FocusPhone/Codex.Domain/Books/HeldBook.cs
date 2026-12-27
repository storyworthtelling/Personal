namespace Codex.Domain.Books;

/// <summary>How pages are taken.</summary>
public enum TakingWay
{
    HandsFree,
    TwoPages,
    OnePage,
}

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
public sealed record HeldPage(string Id, DateTime TakenAt, IReadOnlyList<int> Numbers, double Crisp);

/// <summary>A book being scanned. It waits, whole, for as long as it takes to finish.</summary>
/// <param name="Retaking">The page the next photo replaces.</param>
public sealed record HeldBook(string Id, DateTime StartedAt, BookCard Card, IReadOnlyList<HeldPage> Pages, string? Retaking = null)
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

    /// <summary>
    /// Puts pages just taken where they belong: over the one being retaken, into a gap whose number they carry, or at the end.
    /// </summary>
    public HeldBook With(IReadOnlyList<HeldPage> taken)
    {
        if (Retaking is { } old && Pages.Any(page => page.Id == old))
        {
            var replacing = Pages.ToList();
            var at = replacing.FindIndex(page => page.Id == old);
            // Two pages were taken where one was wanted: the one whose number it is, else the first.
            var number = Count.Numbers[at];
            var chosen = taken.FirstOrDefault(page => number is { } wanted && page.Numbers.Contains(wanted)) ?? taken.FirstOrDefault();
            if (chosen is not null)
            {
                replacing[at] = chosen;
            }
            return this with { Pages = replacing, Retaking = null };
        }

        var pages = Pages.ToList();
        var filling = Count.Missing.Where(missing => taken.Any(page => page.Numbers.Contains(missing))).ToList();
        if (filling.Count > 0)
        {
            var before = Count.Numbers.ToList().FindIndex(number => number > filling[0]);
            if (before >= 0)
            {
                // A gap is often one page of a spread whose other page is already held.
                pages.InsertRange(before, taken.Where(page => page.Numbers.Any(filling.Contains) || !page.Numbers.Any(number => Count.Numbers.Contains(number))));
                return this with { Pages = pages };
            }
        }
        if (AlreadyHeld(taken))
        {
            return this;
        }
        pages.AddRange(taken);
        return this with { Pages = pages };
    }

    // A hand passing over a still book sets the camera off again. It is the same spread when a page carries the number of the
    // one last taken in its place and neither carries the number that should come next, or when both pages' numbers, one after
    // the other, are held. One number alone proves little, since a verse or a year can stand where a page number might.
    private bool AlreadyHeld(IReadOnlyList<HeldPage> taken)
    {
        var numbers = Count.Numbers;
        if (taken.Count == 0 || numbers.Count < taken.Count)
        {
            return false;
        }
        var last = taken.Select((page, i) => (page.Numbers, Before: numbers[numbers.Count - taken.Count + i])).ToList();
        if (last.Any(item => item.Before is { } before && item.Numbers.Contains(before))
            && !last.Any(item => item.Before is { } before && item.Numbers.Contains(before + taken.Count)))
        {
            return true;
        }
        return taken is [var left, var right] && left.Numbers.Any(number => numbers.Contains(number) && numbers.Contains(number + 1) && right.Numbers.Contains(number + 1));
    }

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

    public HeldBook Without(string page) => this with { Pages = Pages.Where(held => held.Id != page).ToList(), Retaking = Retaking == page ? null : Retaking };
}

public enum PageCellKind
{
    Taken,
    Missing,
    Blurred,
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
                book.Count.Repeated.Contains(i) ? PageCellKind.Repeated : blurred.Contains(page.Id) ? PageCellKind.Blurred : PageCellKind.Taken, number, page));
        }
        return cells;
    }
}
