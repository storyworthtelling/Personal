using System.Globalization;
using Index.Domain.Model;

namespace Index.Domain.Worksheet;

/// <summary>
/// D52/D89: the worksheet goes to the reMarkable "on its own" — no button, and its arrival is silent —
/// so something has to decide WHEN without a person in the loop. WorkManager has no native monthly
/// period (only a fixed <c>repeatInterval</c>, and calendar months are not a fixed number of days), so
/// <c>WorksheetDeliveryWorker</c> wakes on the same daily cadence <c>RefreshWorker</c> already uses and
/// asks this pure gate "is today the day?" instead. Pure so the gate is a decision, not a side effect.
/// </summary>
public static class WorksheetDeliverySchedule
{
    /// <summary>The last calendar day of the month — matching mockup 12's own footer ("printed Sep 30"
    /// on the page that opens October): next month's worksheet goes out as this month closes.</summary>
    public static bool IsDueToday(DateOnly today) => today.Day == DateTime.DaysInMonth(today.Year, today.Month);

    /// <summary>
    /// D153/D156, Guard R-G13: has the morning come on which a worksheet that nobody has read yet should
    /// be read? The worksheet for month M goes out on the last day of the month before it (the due day
    /// above), and mockup 13 draws the cycle that follows it: "printed Sep 30", read the next morning,
    /// follow-up "printed Oct 2". So a sheet is due its first read from the first day of the month it is
    /// FOR, and only while it has not been read — <see cref="BudgetMonthStatus.DeliveredToRemarkable"/> is
    /// the whole record of that, which makes the read once-per-sheet and idempotent: a wake that finds the
    /// tablet unreachable, or the extraction failing, leaves the status alone and the next wake tries again.
    ///
    /// <para>Reading it only on the last day of ITS month (the earlier behaviour) made an October sheet
    /// printed Sep 30 first readable on Oct 31, so its follow-up could not begin before Nov 1 and its
    /// written limits were not live for a month.</para>
    /// </summary>
    public static bool IsFirstReadBackDue(DateOnly today, string worksheetYearMonth, BudgetMonthStatus status)
    {
        if (status != BudgetMonthStatus.DeliveredToRemarkable)
        {
            return false;
        }
        var firstDay = DateOnly.ParseExact(worksheetYearMonth + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture);
        return today >= firstDay;
    }

    /// <summary>
    /// Phase 2, release 1: which month's worksheet this wake owes the tablet, or null for none. The last
    /// day of a month owes next month's sheet until it has gone out (as <see cref="IsDueToday"/> always
    /// said); any other day owes THIS month's sheet while it has not gone out, so a last day that failed
    /// (no network, the tablet refusing, the phone off) is made up the next morning, and every morning
    /// after, rather than waiting a month. A month has gone out once its status is past
    /// <see cref="BudgetMonthStatus.Draft"/>; <paramref name="statusOf"/> answers null for a month with no row.
    /// </summary>
    public static string? MonthOwed(DateOnly today, Func<string, BudgetMonthStatus?> statusOf)
    {
        var month = IsDueToday(today) ? TargetYearMonth(today) : BudgetPeriod.YearMonthOf(today);
        return HasGoneOut(statusOf(month)) ? null : month;
    }

    /// <summary>Whether a month's worksheet has reached the tablet: any status past Draft.</summary>
    public static bool HasGoneOut(BudgetMonthStatus? status) => status is { } s && s != BudgetMonthStatus.Draft;

    /// <summary>The month the worksheet is FOR, given today's date — always the month right after today.</summary>
    public static string TargetYearMonth(DateOnly today) =>
        today.AddMonths(1).ToString("yyyy-MM", CultureInfo.InvariantCulture);
}
