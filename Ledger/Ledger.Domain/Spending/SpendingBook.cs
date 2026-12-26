using Index.Domain.Model;

namespace Index.Domain.Spending;

/// <summary>What one category came to over some days. A null category is Uncategorized.</summary>
public sealed record SpendingLine(Guid? CategoryId, string Name, decimal Amount);

/// <summary>One month's spending by category.</summary>
public sealed record SpendingMonth(string YearMonth, IReadOnlyList<SpendingLine> Lines)
{
    public decimal Total => Lines.Sum(l => l.Amount);
}

/// <summary>
/// Everything the month-on-month side draws from, on either phone: the months held (a month nobody measured is absent,
/// never a zero), and last month up to today's date, which is what a month still running is fairly set against.
/// </summary>
/// <param name="LateBanks">Banks whose charges start later than the others', with the first month each has whole.</param>
public sealed record SpendingBook(
    DateOnly AsOf, IReadOnlyList<SpendingMonth> Months, SpendingMonth? LastMonthByNow,
    IReadOnlyList<LateBank>? LateBanks = null)
{
    public const string UncategorizedName = "Uncategorized";

    public string CurrentYearMonth => BudgetPeriod.YearMonthOf(AsOf);

    public SpendingMonth? Find(string yearMonth) => Months.FirstOrDefault(m => m.YearMonth == yearMonth);
}

public sealed record LateBank(string Bank, string FirstYearMonth);

public sealed record SpendingBar(string YearMonth, decimal? Total);

/// <summary>One row of What moved. <paramref name="Previous"/> is null when there is nothing to set it against.</summary>
public sealed record SpendingRow(Guid? CategoryId, string Name, decimal Amount, decimal? Previous)
{
    public decimal Change => Amount - (Previous ?? 0m);
}

/// <summary>The month-on-month side for one picked month (boards 1, 2 and 6), worked out once for both phones.</summary>
/// <param name="PreviousByNow">Where last month stood by this day: the line across its bar. Only while the picked month is running.</param>
public sealed record SpendingView(
    string YearMonth, bool IsRunning, decimal Total, decimal? PreviousTotal, decimal? PreviousByNow,
    IReadOnlyList<SpendingBar> Bars, IReadOnlyList<SpendingRow> Rows)
{
    public const int BarsShown = 6;

    public static SpendingView Build(SpendingBook book, string? pickedYearMonth = null)
    {
        var current = book.CurrentYearMonth;
        var window = Window(current, BarsShown);
        var picked = pickedYearMonth is not null && window.Contains(pickedYearMonth) && book.Find(pickedYearMonth) is not null
            ? pickedYearMonth
            : current;
        var running = picked == current;

        var month = book.Find(picked) ?? new SpendingMonth(picked, []);
        var previous = running ? book.LastMonthByNow : book.Find(BudgetPeriod.PreviousYearMonth(picked));

        return new SpendingView(
            picked, running, month.Total, previous?.Total, running ? previous?.Total : null,
            window.Select(m => new SpendingBar(m, TotalOf(m) ?? (m == current ? 0m : null))).ToList(),
            RowsFor(month, previous));

        decimal? TotalOf(string yearMonth) => book.Find(yearMonth)?.Total;
    }

    /// <summary>The months ending with <paramref name="last"/>, oldest first.</summary>
    public static IReadOnlyList<string> Window(string last, int count)
    {
        var (start, _) = BudgetPeriod.Range(last);
        return Enumerable.Range(0, count).Select(i => BudgetPeriod.YearMonthOf(start.AddMonths(i - count + 1))).ToList();
    }

    // The biggest change first, Uncategorized always last; with nothing to compare, the biggest spend first.
    private static List<SpendingRow> RowsFor(SpendingMonth month, SpendingMonth? previous)
    {
        var names = month.Lines.Concat(previous?.Lines ?? [])
            .GroupBy(l => l.CategoryId is null ? SpendingBook.UncategorizedName : l.CategoryId.ToString()!)
            .Select(g => g.First());
        return names
            .Select(l => new SpendingRow(
                l.CategoryId, l.Name,
                month.Lines.Where(x => x.CategoryId == l.CategoryId).Sum(x => x.Amount),
                previous?.Lines.Where(x => x.CategoryId == l.CategoryId).Sum(x => x.Amount)))
            .Where(r => r.Amount != 0m || r.Previous is not (null or 0m))
            .OrderBy(r => r.CategoryId is null)
            .ThenByDescending(r => Math.Abs(r.Change))
            .ThenBy(r => r.Name, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>One category's year (board 3).</summary>
/// <param name="Usual">The average of the months before the running one, once there are enough to call it usual.</param>
public sealed record CategoryYear(IReadOnlyList<SpendingBar> Bars, decimal? Usual, int UsualMonths)
{
    public const int BarsShown = 12;
    public const int LeastForUsual = 3;

    public static CategoryYear Build(SpendingBook book, Guid? categoryId)
    {
        var current = book.CurrentYearMonth;
        var bars = SpendingView.Window(current, BarsShown)
            .Select(m => new SpendingBar(m, book.Find(m) is { } held
                ? held.Lines.Where(l => l.CategoryId == categoryId).Sum(l => l.Amount)
                : m == current ? 0m : null))
            .ToList();
        var finished = bars.Where(b => b.YearMonth != current && b.Total is not null).Select(b => b.Total!.Value).ToList();
        return new CategoryYear(bars, finished.Count >= LeastForUsual ? finished.Average() : null, finished.Count);
    }
}
