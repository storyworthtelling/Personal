using System.Globalization;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Screens;
using Constitution.Domain.Notices;

namespace Constitution.Domain.Groceries;

/// <summary>
/// "This week’s groceries are ready" (D90), raised at last (Phase 2, release 1). Nothing is offered before the plan exists: the notice waits behind the
/// dog-ear only while the week the screens show is planned, has a dinner to cook, and its list has not yet gone to Keep. Its one button, Send to Keep, opens
/// the same share the Meals tab's Share the list does. One week at a time; the key names the week's Sunday and nothing else.
/// </summary>
public static class KeepHandoff
{
    public const string Prefix = "keep:";

    public static string CauseFor(DateOnly weekStart) => Prefix + KeepSentCodec.Encode(weekStart);

    /// <summary>
    /// States the hand-off for the week <paramref name="read"/> holds, given the Sunday whose list last went to Keep (<paramref name="sentWeek"/>, null for none).
    /// A week that cannot be read now leaves the board as it was. Returns whether the board changed.
    /// </summary>
    public static bool State(NoticeBoard board, MealWeekScreenRead read, DateOnly? sentWeek, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(read);

        if (read is MealWeekScreenRead.Unavailable)
        {
            return false;
        }

        string? offer = null;
        if (read is MealWeekScreenRead.Ready ready
            && ready.Snapshot.Week is { IsPlanned: true } week
            && week.Dinners.Any(dinner => dinner.Kind == DinnerKind.Cooked)
            && sentWeek != week.WeekStart)
        {
            offer = CauseFor(week.WeekStart);
        }

        var changed = false;
        foreach (var notice in board.Waiting().ToList())
        {
            if (notice.Kind == NoticeKind.KeepHandoff && notice.CauseKey != offer)
            {
                changed |= board.Resolve(notice.CauseKey);
            }
        }

        return offer is null ? changed : board.Raise(NoticeKind.KeepHandoff, offer, now) | changed;
    }
}

/// <summary>The Sunday whose list last went to Keep, as the one line kept on the phone. A line that will not read is none sent: the cost is one offer too many.</summary>
public static class KeepSentCodec
{
    private const string Format = "yyyy-MM-dd";

    public static string Encode(DateOnly weekStart) => weekStart.ToString(Format, CultureInfo.InvariantCulture);

    public static DateOnly? Decode(string? text) =>
        DateOnly.TryParseExact(text?.Trim(), Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var week) ? week : null;
}
