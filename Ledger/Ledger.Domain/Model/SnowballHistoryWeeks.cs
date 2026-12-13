namespace Index.Domain.Model;

/// <summary>One week's balance for one loan, for the History charts.</summary>
public sealed record SnowballHistoryPoint(DateOnly WeekOf, decimal Balance);

/// <summary>
/// Phase 2, release 1: what a loan's recorded weeks say that the sheet's formulas cannot. Pure.
/// </summary>
public static class SnowballHistoryWeeks
{

    /// <summary>
    /// The week a paid-off loan reached zero: the first week of its last run of zero balances, provided an
    /// earlier week recorded something owing. Null when the history never saw a balance, or the loan still
    /// owes in its last recorded week. A paid-off card used to print the plan's anchor (this week) instead.
    /// </summary>
    public static DateOnly? PaidOffOn(IReadOnlyList<SnowballHistoryPoint> pointsInWeekOrder)
    {
        var lastOwing = -1;
        for (var i = 0; i < pointsInWeekOrder.Count; i++)
        {
            if (pointsInWeekOrder[i].Balance > 0m)
            {
                lastOwing = i;
            }
        }
        var firstZero = lastOwing + 1;
        return lastOwing >= 0 && firstZero < pointsInWeekOrder.Count ? pointsInWeekOrder[firstZero].WeekOf : null;
    }

    /// <summary>
    /// The weeks nobody recorded between two recorded Fridays, filled the way the sheet filled a missed
    /// week: <c>=(next + previous)/2</c>, which for several missed weeks is an even step from one to the
    /// other, to the cent, however long the gap (owner's ruling: the whole history comes across, with no
    /// hole). Empty when the two are a week apart or less.
    /// </summary>
    public static IReadOnlyList<SnowballHistoryPoint> Between(
        DateOnly lastWeek, decimal lastBalance, DateOnly thisWeek, decimal thisBalance)
    {
        var gaps = (thisWeek.DayNumber - lastWeek.DayNumber) / 7;
        var weeks = new List<SnowballHistoryPoint>();
        for (var step = 1; step < gaps; step++)
        {
            var balance = lastBalance + (thisBalance - lastBalance) * step / gaps;
            weeks.Add(new SnowballHistoryPoint(
                lastWeek.AddDays(7 * step), Math.Round(balance, 2, MidpointRounding.AwayFromZero)));
        }
        return weeks;
    }
}
