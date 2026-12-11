using Constitution.Domain.Calendar;
using Constitution.Domain.Diagnostics;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Screens;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>The dinner hour as the wrist is told it, or none, and how tonight was judged (for the log, as a word).</summary>
public sealed record DinnerAnswer(BeatDinner? Dinner, DinnerJudgement Judged)
{
    /// <summary>
    /// What goes on <c>beat/dinner</c>: the hour and the judgement; no hour because the household gave none; or, for a gather that
    /// failed before the hour was read, "couldn't tell" alone, so the wrist keeps the hour it has.
    /// </summary>
    public DinnerTonight Message => new(Dinner, Unread: Dinner is null && Judged == DinnerJudgement.Failed);
}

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
/// is not a guess of away: it is <see cref="DinnerPresence.Unknown"/> (release E fix round), so no card, the wrist asks again while
/// the hour lasts, and the log says why.</para>
///
/// <para><b>The length</b> is cut to the longest the wire carries and to the minutes left before midnight, so the hour the wrist is told
/// always ends by midnight.</para>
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

        var away = judged switch
        {
            DinnerJudgement.EatingOut or DinnerJudgement.OnTheCalendar => DinnerPresence.Away,
            DinnerJudgement.Home => DinnerPresence.Home,
            _ => DinnerPresence.Unknown,
        };
        return new DinnerAnswer(Wired(hour, away), judged);
    }

    /// <summary>
    /// A gather that failed (release E fix round): "couldn't tell", with the hour when it was read before the failure, and without it
    /// when it wasn't. Never nothing: the wrist's ask is always answered, and well-formed.
    /// </summary>
    public static DinnerAnswer Failed(FamilyDinner? hour) =>
        new(hour is null ? null : Wired(hour, DinnerPresence.Unknown), DinnerJudgement.Failed);

    // The hour in whole minutes, its length cut to what the wire carries and to the minutes left before midnight (at least one).
    private static BeatDinner Wired(FamilyDinner hour, DinnerPresence away)
    {
        var at = new TimeOnly(hour.Start.Hour, hour.Start.Minute);
        var beforeMidnight = (int)(TimeSpan.FromDays(1) - at.ToTimeSpan()).TotalMinutes;
        var minutes = Math.Min(Math.Min(hour.Length.TotalMinutes, BeatLimits.LongestDinner.TotalMinutes), beforeMidnight);
        return new BeatDinner(at, TimeSpan.FromMinutes(Math.Max(1, (int)minutes)), away);
    }
}
