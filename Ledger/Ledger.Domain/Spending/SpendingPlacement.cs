using System.Security.Cryptography;
using System.Text;
using Index.Domain.Model;

namespace Index.Domain.Spending;

/// <summary>Where a charge belongs. <see cref="IsSpending"/> false is money merely moving (D140); a null category is Uncategorized.</summary>
public readonly record struct SpendingPlace(bool IsSpending, Guid? CategoryId);

/// <summary>
/// The one rule for a charge's category: the owner's merchant rule first, then Plaid's own category through
/// <see cref="PlaidCategoryMap"/>, then Uncategorized. A category the owner has renamed is still found by the name it was
/// first mapped under (<see cref="BudgetCategory.MapsFrom"/>), or renaming one would empty every past month of it.
/// </summary>
public sealed class SpendingPlacement
{
    private readonly Dictionary<string, Guid> rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Guid> byName = new(StringComparer.OrdinalIgnoreCase);

    public SpendingPlacement(IEnumerable<MerchantCategoryRule> merchantRules, IEnumerable<BudgetCategory> activeCategories)
    {
        foreach (var rule in merchantRules)
        {
            rules.TryAdd(rule.MerchantName, rule.CategoryId);
        }

        var active = activeCategories.Where(c => c.IsActive).OrderBy(c => c.SortOrder).ThenBy(c => c.Id).ToList();
        foreach (var category in active)
        {
            byName.TryAdd(category.Name, category.Id);
        }
        foreach (var category in active.Where(c => !string.IsNullOrEmpty(c.MapsFrom)))
        {
            byName.TryAdd(category.MapsFrom!, category.Id);
        }

        Fingerprint = Digest();
    }

    /// <summary>Changes when any charge might be placed differently, so stored totals know they are out of date.</summary>
    public string Fingerprint { get; }

    public bool HasRuleFor(string merchant) => rules.ContainsKey(merchant);

    public SpendingPlace Place(string merchant, string? primary, string? detailed)
    {
        if (rules.TryGetValue(merchant, out var ruled))
        {
            return new SpendingPlace(true, ruled);
        }

        var decision = PlaidCategoryMap.Decide(primary, detailed);
        return decision.Kind switch
        {
            PlaidCategoryKind.NotSpending => new SpendingPlace(false, null),
            PlaidCategoryKind.Category when byName.TryGetValue(decision.CategoryName!, out var id) => new SpendingPlace(true, id),
            _ => new SpendingPlace(true, null),
        };
    }

    private string Digest()
    {
        var text = new StringBuilder();
        foreach (var (merchant, category) in rules.OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
        {
            text.Append(merchant.ToUpperInvariant()).Append('\t').Append(category).Append('\n');
        }
        text.Append('\n');
        foreach (var name in PlaidCategoryMap.TargetCategoryNames)
        {
            text.Append(name).Append('\t').Append(byName.TryGetValue(name, out var id) ? id : Guid.Empty).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
