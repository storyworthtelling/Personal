using System.Text.Json;
using Index.Domain.External;
using Index.Domain.Model;
using Index.Domain.Spending;
using Index.Domain.Time;
using Index.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Index.Infrastructure.Spending;

/// <summary>
/// Spending month on month (Release 2, Dec 2026). A month's charges stay on the phone only until the next budget is agreed
/// (D66); after that they live in Index's own sealed Drive file (owner's ruling: "Keep it in index's vault"), and the phone
/// keeps each category's total by day. A charge's category is never stored in the file, so filing a merchant refiles its
/// earlier months: the totals are worked out again whenever the rules they were made with have changed. The owner's
/// install only; hers reads the household snapshot. Log lines are counts and outcomes, never a merchant or an amount.
/// </summary>
public sealed class SpendingHistoryService
{
    public const string FileName = "storyworthtelling-index-spending-sealed.json";

    // Once a day: the banks don't change a finished month oftener than that.
    private static readonly TimeSpan ReadEvery = TimeSpan.FromHours(20);

    // Plaid goes on collecting a newly linked bank's history for a while; until then its answer isn't all of it.
    private static readonly TimeSpan HistorySettles = TimeSpan.FromDays(2);

    private readonly IDbContextFactory<LedgerDbContext> contexts;
    private readonly IPlaidClient plaid;
    private readonly IClock clock;
    private readonly SealedDriveFile sealedFile;
    private readonly Func<string> passphrase;
    private readonly ILogger<SpendingHistoryService>? logger;
    private readonly SemaphoreSlim gate = new(1, 1);

    // What was last opened, for this process only: the charges behind a month are never written to the phone.
    private SpendingArchive? opened;

    public SpendingHistoryService(
        IDbContextFactory<LedgerDbContext> contexts, IPlaidClient plaid, IClock clock, IDriveTextFile file,
        Func<string> passphrase, ILogger<SpendingHistoryService>? logger = null)
    {
        this.contexts = contexts;
        this.plaid = plaid;
        this.clock = clock;
        sealedFile = new SealedDriveFile(file, SpendingArchive.IsNewer);
        this.passphrase = passphrase;
        this.logger = logger;
    }

    private DateOnly Today => CalendarDate.PhoneDay(clock.UtcNow);

    // ---- reading the banks into the file, and the file into daily totals ----

    /// <summary>Brings the file and the phone's daily totals up to date. Never throws for a bank or Drive failing.</summary>
    public async Task<SpendingSyncOutcome> SyncAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var outcome = await SyncInsideAsync(cancellationToken);
            if (outcome != SpendingSyncOutcome.Current)
            {
                logger?.LogWarning("SPENDING HISTORY not up to date: {Outcome}.", outcome);
            }
            return outcome;
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<SpendingSyncOutcome> SyncInsideAsync(CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var state = await db.SpendingReadStates.FirstOrDefaultAsync(cancellationToken);
        var banks = (await db.Institutions.Include(i => i.Accounts).AsNoTracking().ToListAsync(cancellationToken))
            .Where(i => !string.IsNullOrEmpty(i.AccessToken) && i.Accounts.Count > 0).ToList();
        if (state is null && banks.Count == 0)
        {
            return SpendingSyncOutcome.Current; // nothing linked, so nothing to read
        }

        if (string.IsNullOrEmpty(passphrase()))
        {
            return SpendingSyncOutcome.NeedsPassphrase;
        }

        var (read, archive, problem) = await OpenAsync(cancellationToken);
        if (archive is null)
        {
            return problem;
        }

        // The rules first, over the charges the stored totals were made from, so what moves is only the refiling.
        var placement = await PlacementAsync(db, cancellationToken);
        if (state is not null && state.PlacementFingerprint != placement.Fingerprint)
        {
            await RebuildAsync(db, state, archive, placement, moveBudgetTotals: true, cancellationToken);
        }

        var held = archive.Accounts.Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        var due = state?.LastReadUtc is not { } last || clock.UtcNow - last >= ReadEvery
            || banks.Any(b => b.Accounts.Any(a => !held.Contains(KeyFor(b, a))));
        if (!due)
        {
            return SpendingSyncOutcome.Current;
        }

        var pulls = new List<SpendingPull>();
        var failed = 0;
        foreach (var bank in banks)
        {
            try
            {
                pulls.Add(await PullAsync(bank, archive, cancellationToken));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger?.LogWarning(ex, "A bank’s past charges could not be read; tried again next time.");
            }
        }

        var written = SpendingSyncOutcome.Current;
        if (pulls.Count > 0)
        {
            archive = pulls.Aggregate(archive, (a, pull) => a.With(pull));
            written = await WriteAsync(read!, archive, pulls, cancellationToken) is { } merged
                ? Keep(merged)
                : SpendingSyncOutcome.TryAgain;
            archive = opened ?? archive;
        }

        state ??= db.SpendingReadStates.Add(new SpendingReadState()).Entity;
        if (failed == 0 && written == SpendingSyncOutcome.Current)
        {
            state.LastReadUtc = clock.UtcNow;
        }
        await RebuildAsync(db, state, archive, placement, moveBudgetTotals: false, cancellationToken);

        logger?.LogInformation(
            "SPENDING HISTORY read {Banks} banks, {Failed} failed; {Charges} charges held.", pulls.Count, failed, archive.Charges.Count);
        return failed > 0 ? SpendingSyncOutcome.TryAgain : written;

        SpendingSyncOutcome Keep(SpendingArchive merged)
        {
            opened = merged;
            return SpendingSyncOutcome.Current;
        }
    }

    private async Task<(SealedRead? Read, SpendingArchive? Archive, SpendingSyncOutcome Problem)> OpenAsync(CancellationToken cancellationToken)
    {
        var read = await sealedFile.ReadAsync(passphrase(), cancellationToken);
        switch (read.Status)
        {
            case SealedReadStatus.Absent:
                return (read, SpendingArchive.Empty, SpendingSyncOutcome.Current);
            case SealedReadStatus.Loaded when SpendingArchive.FromJson(read.Plaintext!) is { } archive:
                opened = archive;
                return (read, archive, SpendingSyncOutcome.Current);
            case SealedReadStatus.Unreachable:
                return (null, null, SpendingSyncOutcome.TryAgain);
            default:
                return (null, null, SpendingSyncOutcome.Locked);
        }
    }

    // Null when it didn't land. A file that moved since it was read is read again and the banks' answers laid over that.
    private async Task<SpendingArchive?> WriteAsync(
        SealedRead read, SpendingArchive archive, IReadOnlyList<SpendingPull> pulls, CancellationToken cancellationToken)
    {
        var result = await sealedFile.WriteAsync(archive.ToJson(), passphrase(), read, SealedWriteOptions.Default, cancellationToken);
        if (result.Outcome == SealedWriteOutcome.Conflict)
        {
            var (again, theirs, _) = await OpenAsync(cancellationToken);
            if (theirs is null)
            {
                return null;
            }
            archive = pulls.Aggregate(theirs, (a, pull) => a.With(pull));
            result = await sealedFile.WriteAsync(archive.ToJson(), passphrase(), again!, SealedWriteOptions.Default, cancellationToken);
        }

        if (!result.Succeeded)
        {
            logger?.LogWarning("The spending file was not written: {Outcome}.", result.Outcome);
        }
        return result.Succeeded ? archive : null;
    }

    private async Task<SpendingPull> PullAsync(Institution bank, SpendingArchive archive, CancellationToken cancellationToken)
    {
        var today = Today;
        var keyById = bank.Accounts.ToDictionary(a => a.AccountId, a => KeyFor(bank, a));
        var from = archive.ReadFrom(keyById.Values.ToHashSet(StringComparer.Ordinal), today);
        var charges = await plaid.GetEveryTransactionAsync(bank.AccessToken, keyById.Keys.ToList(), from, today, cancellationToken);
        var settled = clock.UtcNow - bank.CreatedAtUtc >= HistorySettles;

        return new SpendingPull(
            bank.Accounts.Select(a => new ArchivedAccount(KeyFor(bank, a), bank.Name, a.Name, today, settled)).DistinctBy(a => a.Key).ToList(),
            from,
            charges.Where(c => keyById.ContainsKey(c.AccountId)).Select(c => new ArchivedCharge(
                c.TransactionId, keyById[c.AccountId], CalendarDate.Of(c.Date),
                string.IsNullOrEmpty(c.MerchantName) ? c.Name : c.MerchantName!, (decimal)c.Amount, c.Pending,
                c.CategoryPrimary, c.CategoryDetailed)).ToList());
    }

    private static string KeyFor(Institution bank, Account account) => ArchivedAccount.KeyFor(bank.Name, account.Name, account.Mask);

    private static async Task<SpendingPlacement> PlacementAsync(LedgerDbContext db, CancellationToken cancellationToken) => new(
        await db.MerchantCategoryRules.AsNoTracking().ToListAsync(cancellationToken),
        await db.BudgetCategories.AsNoTracking().Where(c => c.IsActive).ToListAsync(cancellationToken));

    // moveBudgetTotals: a refiled merchant's money also moves between the kept totals the rest of Budget reads (last
    // month's line, the tracking-only history), by the difference alone, since those months may hold money this file never saw.
    private async Task RebuildAsync(
        LedgerDbContext db, SpendingReadState state, SpendingArchive archive, SpendingPlacement placement,
        bool moveBudgetTotals, CancellationToken cancellationToken)
    {
        var before = await db.SpendingDays.ToListAsync(cancellationToken);
        var after = archive.Charges
            .Select(c => (c.Date, c.Amount, Place: placement.Place(c.Merchant, c.Primary, c.Detailed)))
            .Where(c => c.Place.IsSpending)
            .GroupBy(c => (c.Date, c.Place.CategoryId))
            .Select(g => new SpendingDay { Date = g.Key.Date, CategoryId = g.Key.CategoryId, Amount = g.Sum(c => c.Amount) })
            .ToList();

        if (moveBudgetTotals)
        {
            var current = BudgetPeriod.YearMonthOf(Today);
            var moved = after.Select(d => (d, 1m)).Concat(before.Select(d => (d, -1m)))
                .Where(x => x.d.CategoryId is not null)
                .GroupBy(x => (Month: BudgetPeriod.YearMonthOf(x.d.Date), Category: x.d.CategoryId!.Value))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.d.Amount * x.Item2));
            var months = await db.BudgetMonths.AsNoTracking().ToDictionaryAsync(m => m.Id, m => m.YearMonth, cancellationToken);
            // A month whose charges are still on this phone was already added up again as the merchant was refiled.
            var onPhone = (await db.Transactions.AsNoTracking().Select(t => t.Date).ToListAsync(cancellationToken))
                .Select(BudgetPeriod.YearMonthOf).ToHashSet(StringComparer.Ordinal);
            foreach (var total in await db.BudgetCategoryAmounts.ToListAsync(cancellationToken))
            {
                if (months.TryGetValue(total.BudgetMonthId, out var yearMonth) && yearMonth != current
                    && !onPhone.Contains(yearMonth)
                    && moved.TryGetValue((yearMonth, total.CategoryId), out var difference))
                {
                    total.ActualAmount += difference;
                }
            }
        }

        db.SpendingDays.RemoveRange(before);
        db.SpendingDays.AddRange(after);
        state.PlacementFingerprint = placement.Fingerprint;
        state.FirstMonthByBankJson = JsonSerializer.Serialize(archive.FirstMonthByBank());
        await db.SaveChangesAsync(cancellationToken);
    }

    // ---- what the screens draw from ----

    /// <summary>Everything the month-on-month side needs, from the phone alone.</summary>
    public async Task<SpendingBook> GetBookAsync(CancellationToken cancellationToken)
    {
        var today = Today;
        var current = BudgetPeriod.YearMonthOf(today);
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        var categories = await db.BudgetCategories.AsNoTracking().ToListAsync(cancellationToken);
        var names = categories.ToDictionary(c => c.Id, c => c.Name);
        var days = await db.SpendingDays.AsNoTracking().ToListAsync(cancellationToken);
        var state = await db.SpendingReadStates.AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var firstByBank = JsonSerializer.Deserialize<Dictionary<string, string>>(state?.FirstMonthByBankJson ?? "{}") ?? [];
        var firstHeld = firstByBank.Values.Order(StringComparer.Ordinal).FirstOrDefault();

        SpendingMonth Sum(string yearMonth, IEnumerable<(Guid? Category, decimal Amount)> amounts) => new(yearMonth, amounts
            .GroupBy(a => a.Category is { } id && names.ContainsKey(id) ? a.Category : null)
            .Select(g => new SpendingLine(g.Key, g.Key is { } id ? names[id] : SpendingBook.UncategorizedName, g.Sum(a => a.Amount)))
            .ToList());

        var months = new Dictionary<string, SpendingMonth>(StringComparer.Ordinal);

        // Months from before the banks' history: only what Budget itself kept, and only if it kept anything.
        var kept = await db.BudgetMonths.AsNoTracking().ToListAsync(cancellationToken);
        var amounts = (await db.BudgetCategoryAmounts.AsNoTracking().ToListAsync(cancellationToken)).ToLookup(a => a.BudgetMonthId);
        foreach (var month in kept.Where(m => string.CompareOrdinal(m.YearMonth, current) < 0))
        {
            var spent = amounts[month.Id].Where(a => a.ActualAmount != 0m).ToList();
            if (spent.Count > 0)
            {
                months[month.YearMonth] = Sum(month.YearMonth, spent.Select(a => ((Guid?)a.CategoryId, a.ActualAmount)));
            }
        }

        var byMonth = days.ToLookup(d => BudgetPeriod.YearMonthOf(d.Date));
        if (firstHeld is not null)
        {
            for (var month = firstHeld; string.CompareOrdinal(month, current) <= 0; month = Next(month))
            {
                months[month] = Sum(month, byMonth[month].Select(d => (d.CategoryId, d.Amount)));
            }
        }

        // The running month is the one This month draws, from the same rows.
        var (start, end) = BudgetPeriod.OffsetRange(current);
        var live = (await db.Transactions.AsNoTracking().Where(t => t.Date >= start && t.Date <= end).ToListAsync(cancellationToken))
            .Where(IsSpending).ToList();
        if (live.Count > 0 || !months.ContainsKey(current))
        {
            months[current] = Sum(current, live.Select(t => (t.CategoryId, t.Amount)));
        }

        var previous = BudgetPeriod.PreviousYearMonth(current);
        var byNow = firstHeld is not null && string.CompareOrdinal(previous, firstHeld) >= 0
            ? Sum(previous, byMonth[previous].Where(d => d.Date.Day <= today.Day).Select(d => (d.CategoryId, d.Amount)))
            : null;

        return new SpendingBook(
            today, months.Values.OrderBy(m => m.YearMonth, StringComparer.Ordinal).ToList(), byNow,
            firstByBank.Select(b => new LateBank(b.Key, b.Value)).OrderBy(b => b.FirstYearMonth, StringComparer.Ordinal).ToList());
    }

    private static string Next(string yearMonth) => BudgetPeriod.YearMonthOf(BudgetPeriod.Range(yearMonth).Start.AddMonths(1));

    private static bool IsSpending(Transaction t) =>
        t.CategoryId is not null || !PlaidCategoryMap.IsNotSpending(t.PlaidCategoryPrimary, t.PlaidCategoryDetailed);

    /// <summary>A month's charges in one category (null for Uncategorized), newest first; null when they are only in the
    /// sealed file and it couldn't be opened.</summary>
    public async Task<IReadOnlyList<SpendingCharge>?> GetChargesAsync(Guid? categoryId, string yearMonth, CancellationToken cancellationToken)
    {
        await using var db = await contexts.CreateDbContextAsync(cancellationToken);
        if (yearMonth == BudgetPeriod.YearMonthOf(Today))
        {
            var (start, end) = BudgetPeriod.OffsetRange(yearMonth);
            var live = await db.Transactions.AsNoTracking().Where(t => t.Date >= start && t.Date <= end).ToListAsync(cancellationToken);
            if (live.Count > 0)
            {
                var accounts = await db.Accounts.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Name, cancellationToken);
                return live.Where(t => IsSpending(t) && t.CategoryId == categoryId)
                    .OrderByDescending(t => t.Date)
                    .Select(t => new SpendingCharge(
                        t.PlaidTransactionId, CalendarDate.Of(t.Date), t.MerchantName, t.Amount,
                        accounts.GetValueOrDefault(t.AccountId, string.Empty), t.Pending, SpendingWords.BankSays(t.PlaidCategoryPrimary)))
                    .ToList();
            }
        }

        if (await ArchiveAsync(cancellationToken) is not { } archive)
        {
            return null;
        }

        var placement = await PlacementAsync(db, cancellationToken);
        var names = archive.Accounts.ToDictionary(a => a.Key, a => a.Name);
        return archive.Charges
            .Where(c => BudgetPeriod.YearMonthOf(c.Date) == yearMonth
                && placement.Place(c.Merchant, c.Primary, c.Detailed) is { IsSpending: true } place && place.CategoryId == categoryId)
            .OrderByDescending(c => c.Date)
            .Select(c => new SpendingCharge(
                c.Id, c.Date, c.Merchant, c.Amount, names.GetValueOrDefault(c.AccountKey, string.Empty), c.Pending,
                SpendingWords.BankSays(c.Primary)))
            .ToList();
    }

    /// <summary>How many charges a merchant has in every month but <paramref name="yearMonth"/>, and what they come to; null when
    /// the file couldn't be opened.</summary>
    public async Task<(int Count, decimal Amount)?> TallyOtherMonthsAsync(string merchant, string yearMonth, CancellationToken cancellationToken)
    {
        if (await ArchiveAsync(cancellationToken) is not { } archive)
        {
            return null;
        }
        var others = archive.Charges.Where(c =>
            string.Equals(c.Merchant, merchant, StringComparison.OrdinalIgnoreCase) && BudgetPeriod.YearMonthOf(c.Date) != yearMonth).ToList();
        return (others.Count, others.Sum(c => c.Amount));
    }

    private async Task<SpendingArchive?> ArchiveAsync(CancellationToken cancellationToken)
    {
        if (opened is not null)
        {
            return opened;
        }
        if (string.IsNullOrEmpty(passphrase()))
        {
            return null;
        }
        await gate.WaitAsync(cancellationToken);
        try
        {
            return opened ?? (await OpenAsync(cancellationToken)).Archive;
        }
        finally
        {
            gate.Release();
        }
    }
}
