using System.Globalization;
using Index.Domain.Model;
using Storyworthtelling.Time;

namespace Index.Domain.Spending;

/// <summary>What the month-on-month screens say. More and less are words: rose is only ever a limit passed (D48).</summary>
public static class SpendingWords
{
    public const string ThisMonthSide = "This month";
    public const string MonthOnMonthSide = "Month on month";
    public const string WhatMoved = "What moved";
    public const string WhereItWent = "Where it went";
    public const string NothingYet = "Nothing spent yet.";
    public const string Reading = "Reading past months from your banks…";
    public const string SortOnce = "Give a merchant a category once and Index files it there every time.";
    public const string EarlierMoveToo = "The earlier charges move too, so every month is counted the same way.";
    public const string NewCategory = "New category";

    public const string ChargesUnreadable = "These charges are kept in your Drive, and Index couldn’t open them.";
    public const string NotInSummaryYet = "Month on month comes with the owner’s next update.";
    public const string NoticeHeadline = "Past months aren’t up to date";

    /// <summary>What the dog-ear says when past months couldn't be read, or null when there is nothing to say.</summary>
    public static string? Notice(SpendingSyncOutcome outcome) => outcome switch
    {
        SpendingSyncOutcome.NeedsPassphrase => "Index keeps past charges in your Drive, locked with your vault passphrase. Enter it in Settings, under Vault.",
        SpendingSyncOutcome.Locked => "The file of past charges in your Drive didn’t open with this vault passphrase. Index left it as it was.",
        SpendingSyncOutcome.TryAgain => "Your Drive or one of your banks didn’t answer. Index tries again the next time you open this page.",
        _ => null,
    };

    /// <summary>"December so far", or "November" once it is over.</summary>
    public static string Month(string yearMonth, bool running) =>
        running ? $"{BudgetPeriod.DisplayMonthName(yearMonth)} so far" : BudgetPeriod.DisplayMonthName(yearMonth);

    /// <summary>"$94 more", "$78 less", "The same".</summary>
    public static string Change(decimal amount, decimal previous)
    {
        var dollars = Math.Round(amount - previous, 0, MidpointRounding.AwayFromZero);
        return dollars == 0m ? "The same" : $"{PlanMoney.Whole(Math.Abs(dollars))} {(dollars > 0m ? "more" : "less")}";
    }

    /// <summary>"$111 more than by this day in November", "$143 less than October", or nothing to compare.</summary>
    public static string? Headline(string yearMonth, bool running, decimal total, decimal? previous)
    {
        if (previous is not { } before)
        {
            return null;
        }
        var month = BudgetPeriod.DisplayMonthName(BudgetPeriod.PreviousYearMonth(yearMonth));
        var change = Change(total, before);
        var than = change == "The same" ? "as" : "than";
        return running ? $"{change} {than} by this day in {month}" : $"{change} {than} {month}";
    }

    /// <summary>The paler bar's name in the key: "November by the 26th", or "October".</summary>
    public static string PreviousKey(string yearMonth, bool running, DateOnly asOf)
    {
        var previous = BudgetPeriod.PreviousYearMonth(yearMonth);
        var name = BudgetPeriod.DisplayMonthName(previous);
        return running ? $"{name} by the {Ordinal(Math.Min(asOf.Day, BudgetPeriod.Range(previous).End.Day))}" : name;
    }

    /// <summary>"3 visits, 1 by November 26"; "2 visits, none in October"; just "3 visits" with nothing to compare.</summary>
    public static string Visits(MerchantChange merchant, string yearMonth, bool running, DateOnly asOf)
    {
        var visits = Quantities.Count(merchant.Visits, "visit");
        if (merchant.Previous is null)
        {
            return visits;
        }
        var previous = BudgetPeriod.PreviousYearMonth(yearMonth);
        var month = BudgetPeriod.DisplayMonthName(previous);
        var before = merchant.PreviousVisits == 0 ? "none" : merchant.PreviousVisits.ToString(CultureInfo.InvariantCulture);
        var when = running ? $"by {month} {Math.Min(asOf.Day, BudgetPeriod.Range(previous).End.Day)}" : $"in {month}";
        return $"{visits}, {before} {when}";
    }

    public static string Usual(CategoryYear year) =>
        $"The dashed line is a usual month, {PlanMoney.Whole(year.Usual ?? 0m)}: the average of the {year.UsualMonths} before.";

    /// <summary>"All 11 charges", the line that lengthens the note.</summary>
    public static string AllCharges(int count) => count == 1 ? "The 1 charge" : $"All {Quantities.Count(count, "charge")}";

    /// <summary>"2 charges · Bank says home improvement".</summary>
    public static string Unsorted(UnsortedMerchant merchant)
    {
        var charges = Quantities.Count(merchant.Charges, "charge");
        return merchant.BankSays is { } says ? $"{charges} · Bank says {says}" : charges;
    }

    public static string UnsortedCount(int merchants) => $"{Quantities.Count(merchants, "merchant")} with no category yet";

    /// <summary>"3 charges this month, $31.20", and "14 charges in earlier months, $163.80" when any are held.</summary>
    public static string MerchantTally(string when, int count, decimal amount) =>
        $"{Quantities.Count(count, "charge")} {when}, {PlanMoney.Balance(amount)}";

    /// <summary>Why some bars are empty, or lower than they look: a month the banks didn't share, or a bank that starts late.</summary>
    public static string? HistoryNote(SpendingBook book, IReadOnlyList<SpendingBar> bars)
    {
        var firstHeld = bars.FirstOrDefault(b => b.Total is not null)?.YearMonth;
        if (firstHeld is null)
        {
            return null;
        }
        if (bars[0].Total is null)
        {
            return $"Your banks shared spending from {BudgetPeriod.DisplayMonthName(firstHeld)} on. Earlier months stay empty.";
        }
        var late = (book.LateBanks ?? [])
            .Where(b => string.CompareOrdinal(b.FirstYearMonth, firstHeld) > 0).ToList();
        return late.Count switch
        {
            0 => null,
            1 => $"{late[0].Bank} is counted from {BudgetPeriod.DisplayMonthName(late[0].FirstYearMonth)} on.",
            _ => "Some banks are counted only from the month they were linked.",
        };
    }

    /// <summary>Plaid's own label in plain words: "HOME_IMPROVEMENT" reads "home improvement".</summary>
    public static string? BankSays(string? primary) =>
        string.IsNullOrWhiteSpace(primary) || primary is "OTHER" ? null : primary.Replace('_', ' ').ToLowerInvariant();

    /// <summary>The chart in one sentence, for TalkBack.</summary>
    public static string ChartSummary(IReadOnlyList<SpendingBar> bars) => string.Join(", ", bars.Select(b =>
        b.Total is { } total ? $"{BudgetPeriod.DisplayMonthName(b.YearMonth)} {PlanMoney.Whole(total)}" : $"{BudgetPeriod.DisplayMonthName(b.YearMonth)} not known"));

    private static string Ordinal(int day) => (day % 100) is 11 or 12 or 13 ? $"{day}th" : (day % 10) switch
    {
        1 => $"{day}st",
        2 => $"{day}nd",
        3 => $"{day}rd",
        _ => $"{day}th",
    };
}
