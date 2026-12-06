using Constitution.Domain.Calendar;
using Constitution.Domain.Diagnostics;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Screens;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>The dinner hour as the wrist is told it, or none, and how tonight was judged (for the log, as a word).</summary>
public sealed record DinnerAnswer(BeatDinner? Dinner, DinnerJudgement Judged);

/// <summary>
/// The phone's half of the eating-out card (P14 E2, W-9.1.3, A28): the household's dinner hour, and whether the person is away for it
/// tonight. Pure.
///
/// <para><b>The hour</b> is the household rhythm's dinner start and length (Foreword owns it; Constitution's <c>HouseholdMirror</c> follows
/// it into the planning setup, which <see cref="SetupRules"/> reads). A setup that gave none is <see cref="FamilyDinner.Assumed"/>, a
/// stand-in nobody chose, and no card is timed by it.</para>
///
/// <para><b>Away</b> needs no location and no new permission: tonight's planned dinner is eating out, or something on the person's
/// calendars (their own, the family's, a child's event they are on the hook for) overlaps the dinner window, which is the meal
/// planner's own rule for who is home at dinner (<c>MealFacts.IsHome</c>), over the same busy time. A calendar that could not be read
/// is not a guess of away: the card would come on an evening at home, so it doesn't, and the log says why.</para>
/// </summary>
public static class DinnerAway
{
    /// <summary>The household's dinner hour, or null when none was given (the stand-in) or there is no setup.</summary>
    public static FamilyDinner? HourOf(SetupRules? setup) =>
        setup is null || setup.Assumed.Contains(AssumedSetting.DinnerTime) ? null : setup.Rules.Dinner;

    /// <summary>What tonight's planned dinner is, from the saved week; null when there is no week to read or no evening for the day.</summary>
    public static DinnerKind? Tonight(MealWeekScreenRead? meals, DateOnly day) =>
        meals is MealWeekScreenRead.Ready ready ? ready.Snapshot.Week.Dinners.FirstOrDefault(dinner => dinner.Day == day)?.Kind : null;

    /// <summary>Whether the calendars need reading at all: only with an hour to judge, and not when tonight's plan already says out.</summary>
    public static bool AsksTheCalendar(FamilyDinner? hour, DinnerKind? tonight) => hour is not null && tonight != DinnerKind.EatOut;

    /// <param name="hour">The household's dinner hour (<see cref="HourOf"/>).</param>
    /// <param name="zone">The household's clock.</param>
    /// <param name="day">Today, on that clock.</param>
    /// <param name="tonight">Tonight's planned dinner (<see cref="Tonight"/>).</param>
    /// <param name="busy">The person's busy time for the day, or null when it wasn't read.</param>
    public static DinnerAnswer Judge(FamilyDinner? hour, TimeZoneInfo zone, DateOnly day, DinnerKind? tonight, BusyTime? busy)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (hour is null)
        {
            return new DinnerAnswer(null, DinnerJudgement.NoHour);
        }

        DinnerJudgement judged;
        if (tonight == DinnerKind.EatOut)
        {
            judged = DinnerJudgement.EatingOut;
        }
        else if (busy is null || !busy.IsComplete)
        {
            judged = DinnerJudgement.CalendarUnread;
        }
        else
        {
            var (start, end) = ZoneClock.Window(day, hour.Start, hour.Length, zone);
            judged = busy.Busy.Any(interval => interval.Overlaps(start, end)) ? DinnerJudgement.OnTheCalendar : DinnerJudgement.Home;
        }

        var at = new TimeOnly(hour.Start.Hour, hour.Start.Minute);
        var length = TimeSpan.FromMinutes(Math.Max(1, (int)Math.Min(hour.Length.TotalMinutes, BeatLimits.LongestDinner.TotalMinutes)));
        var away = judged is DinnerJudgement.EatingOut or DinnerJudgement.OnTheCalendar;
        return new DinnerAnswer(new BeatDinner(at, length, away), judged);
    }
}
