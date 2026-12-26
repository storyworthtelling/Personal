using System.Text.Json;

namespace Index.Domain.Spending;

/// <summary>One charge as the bank reported it, kept in the sealed Drive file. No category: a charge's category is
/// always worked out from the rules as they stand (<see cref="SpendingPlacement"/>), so filing a merchant moves its
/// earlier charges too (owner's ruling, Dec 2026).</summary>
/// <param name="AccountKey"><see cref="ArchivedAccount.Key"/> of the account it was made on.</param>
public sealed record ArchivedCharge(
    string Id, string AccountKey, DateOnly Date, string Merchant, decimal Amount, bool Pending = false,
    string? Primary = null, string? Detailed = null)
{
    // A charge is private: a log line that interpolates one gets nothing.
    public override string ToString() => nameof(ArchivedCharge);
}

/// <summary>An account whose charges are in the archive.</summary>
/// <param name="Key">Bank, account and its masked number: the same after a bank is linked again, when Plaid gives
/// everything a new id.</param>
/// <param name="FullyRead">Whether everything the bank shares has been asked for. False while a bank is newly linked,
/// when Plaid is still collecting its history.</param>
public sealed record ArchivedAccount(string Key, string Bank, string Name, DateOnly LastRead, bool FullyRead)
{
    public static string KeyFor(string bank, string account, string? mask) => $"{bank}|{account}|{mask}";

    public override string ToString() => nameof(ArchivedAccount);
}

/// <summary>What one bank answered: every charge on <paramref name="Accounts"/> from <paramref name="From"/> on.</summary>
public sealed record SpendingPull(
    IReadOnlyList<ArchivedAccount> Accounts, DateOnly From, IReadOnlyList<ArchivedCharge> Charges);

/// <summary>
/// Index's own sealed file of past charges in the owner's Drive (owner's ruling, Dec 2026: "Keep it in index's vault").
/// The phone keeps a month's charges only until the next budget is agreed (D66); this is where the older ones are read.
/// </summary>
public sealed record SpendingArchive(
    int Schema, IReadOnlyList<ArchivedAccount> Accounts, IReadOnlyList<ArchivedCharge> Charges)
{
    public const int CurrentSchema = 1;

    /// <summary>A charge can change for a while after it is made (it posts, or a tip is added), so a read overlaps the last one.</summary>
    public const int OverlapDays = 45;

    /// <summary>The most history Plaid ever shares.</summary>
    public const int MostDays = 730;

    public static SpendingArchive Empty { get; } = new(CurrentSchema, [], []);

    /// <summary>
    /// Lays a bank's answer over what is held. Inside the days the answer covers it is the whole truth, so what was held
    /// there for those accounts goes; before them, what was held stays, since a bank linked again may share less than it
    /// once did. A charge still pending that the answer no longer has was reversed or has posted under a new id.
    /// </summary>
    public SpendingArchive With(SpendingPull pull)
    {
        var keys = pull.Accounts.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        var ids = pull.Charges.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        var firstByAccount = pull.Charges.GroupBy(c => c.AccountKey).ToDictionary(g => g.Key, g => g.Min(c => c.Date));

        bool Stays(ArchivedCharge held)
        {
            if (ids.Contains(held.Id))
            {
                return false;
            }
            if (!keys.Contains(held.AccountKey) || held.Date < pull.From)
            {
                return true;
            }
            return !held.Pending && !(firstByAccount.TryGetValue(held.AccountKey, out var first) && held.Date >= first);
        }

        var charges = Charges.Where(Stays).Concat(pull.Charges)
            .OrderBy(c => c.Date).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
        var accounts = Accounts.Where(a => !keys.Contains(a.Key)).Concat(pull.Accounts)
            .OrderBy(a => a.Key, StringComparer.Ordinal).ToList();
        return this with { Accounts = accounts, Charges = charges };
    }

    /// <summary>The day to ask a bank from: everything it shares while any of these accounts hasn't been fully read, else a
    /// little before the last read.</summary>
    public DateOnly ReadFrom(IReadOnlyCollection<string> accountKeys, DateOnly today)
    {
        var known = Accounts.Where(a => accountKeys.Contains(a.Key) && a.FullyRead).ToList();
        return known.Count < accountKeys.Count
            ? today.AddDays(-MostDays)
            : known.Min(a => a.LastRead).AddDays(-OverlapDays);
    }

    /// <summary>The first month each bank has whole. A bank's first charge in the first week of a month counts as the month held.</summary>
    public IReadOnlyDictionary<string, string> FirstMonthByBank()
    {
        const int FirstWeek = 7;
        var banks = Accounts.ToDictionary(a => a.Key, a => a.Bank);
        return Charges.Where(c => banks.ContainsKey(c.AccountKey))
            .GroupBy(c => banks[c.AccountKey])
            .ToDictionary(g => g.Key, g =>
            {
                var first = g.Min(c => c.Date);
                return Model.BudgetPeriod.YearMonthOf(first.Day <= FirstWeek ? first : first.AddMonths(1));
            });
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    public static SpendingArchive? FromJson(string json)
    {
        try
        {
            var read = JsonSerializer.Deserialize<SpendingArchive>(json);
            return read is { Accounts: not null, Charges: not null } ? read : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether a newer Index wrote it, so this build must leave it alone.</summary>
    public static bool IsNewer(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty(nameof(Schema), out var schema)
                && schema.TryGetInt32(out var number) && number > CurrentSchema;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
