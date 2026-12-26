namespace Index.Domain.Spending;

/// <summary>A charge as a screen lists it, wherever it was read from.</summary>
/// <param name="AccountName">The account it was made on.</param>
public sealed record SpendingCharge(
    string Id, DateOnly Date, string Merchant, decimal Amount, string AccountName, bool Pending, string? BankSays = null)
{
    public override string ToString() => nameof(SpendingCharge);
}

/// <summary>One merchant's part in a category's change.</summary>
public sealed record MerchantChange(string Merchant, decimal Amount, int Visits, decimal? Previous, int PreviousVisits)
{
    public decimal Change => Amount - (Previous ?? 0m);

    /// <summary>The merchants behind the change, the biggest change first. <paramref name="before"/> is null when the earlier
    /// charges couldn't be read, which is not the same as there being none.</summary>
    public static IReadOnlyList<MerchantChange> Between(IReadOnlyList<SpendingCharge> now, IReadOnlyList<SpendingCharge>? before)
    {
        var comparer = StringComparer.OrdinalIgnoreCase;
        return now.Concat(before ?? []).Select(c => c.Merchant).Distinct(comparer)
            .Select(merchant =>
            {
                var here = now.Where(c => comparer.Equals(c.Merchant, merchant)).ToList();
                var there = before?.Where(c => comparer.Equals(c.Merchant, merchant)).ToList();
                return new MerchantChange(merchant, here.Sum(c => c.Amount), here.Count, there?.Sum(c => c.Amount), there?.Count ?? 0);
            })
            .OrderByDescending(m => Math.Abs(m.Change))
            .ThenBy(m => m.Merchant, StringComparer.Ordinal)
            .ToList();
    }
}

/// <summary>A merchant with no category yet (board 4), the most spent first.</summary>
public sealed record UnsortedMerchant(string Merchant, int Charges, decimal Amount, string? BankSays)
{
    public static IReadOnlyList<UnsortedMerchant> From(IReadOnlyList<SpendingCharge> uncategorized) =>
        uncategorized.GroupBy(c => c.Merchant, StringComparer.OrdinalIgnoreCase)
            .Select(g => new UnsortedMerchant(
                g.First().Merchant, g.Count(), g.Sum(c => c.Amount), g.Select(c => c.BankSays).FirstOrDefault(s => s is not null)))
            .OrderByDescending(m => Math.Abs(m.Amount))
            .ThenBy(m => m.Merchant, StringComparer.Ordinal)
            .ToList();
}
