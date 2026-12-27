using System.Globalization;

namespace Codex.Domain.Music;

/// <summary>
/// Decides whether the weekly "New for you" picks are due — pure date logic, so the WorkManager worker
/// stays a thin trigger. Picks are due on Fridays (owner-local), at most once per ISO week: generating
/// earlier the same week (or already this Friday) means this week's picks are in hand. A Friday that was missed (no
/// network, the phone off) is owed on the days after it until its picks land; one never generated waits for a Friday.
/// </summary>
public static class FridayPicksSchedule
{
    public static bool IsDue(DateTimeOffset now, DateTimeOffset? lastGenerated)
    {
        if (lastGenerated is not { } last)
        {
            return now.DayOfWeek == DayOfWeek.Friday;
        }

        var daysSinceFriday = ((int)now.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7;
        return last.DateTime < WeekStart(now.DateTime.AddDays(-daysSinceFriday));
    }

    // The Monday of a date's ISO week, at midnight.
    private static DateTime WeekStart(DateTime date) => ISOWeek.ToDateTime(ISOWeek.GetYear(date), ISOWeek.GetWeekOfYear(date), DayOfWeek.Monday);
}
