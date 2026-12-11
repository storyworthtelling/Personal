using Constitution.Domain.Calendar;
using Constitution.Domain.Diagnostics;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Screens;
using Constitution.Domain.Recipes;
using Constitution.Infrastructure.Beat;
using Watch.Domain;
using Watch.Domain.Beat;
using static Constitution.Tests.Calendar.InventedFamily;

namespace Constitution.Tests.Beat;

/// <summary>
/// The phone's half of the eating-out card (P14 E2, W-9.1.3, A28): the dinner hour is the household rhythm's, as the planning setup
/// holds it (Foreword owns it; Constitution's mirror follows it), and "away" is judged with no location at all: tonight's planned
/// dinner is eating out, or the person's calendars hold something across the dinner window, by the meal planner's own rule for who
/// is home at dinner. The invented household eats at six for an hour.
/// </summary>
public class DinnerAwayTests
{
    private static SetupRules Said(PlanningRules? rules = null) => new(rules ?? Rules(), []);

    private static SetupRules Assumed() => new(Rules(dinner: FamilyDinner.Assumed), [AssumedSetting.DinnerTime]);

    private static MealWeekScreenRead Week(DinnerChoice monday)
    {
        var dinners = Enumerable.Range(0, MealWeek.Evenings)
            .Select(offset => Sunday.AddDays(offset))
            .Select(day => day == Monday ? monday : DinnerChoice.Leftovers(day, "Leftovers."));
        return new MealWeekScreenRead.Ready(new MealWeekSnapshot(MealWeek.Planned(Sunday, dinners), new Dictionary<RecipeId, DishFacts>()));
    }

    private static BusyTime SamsMonday(HouseholdCalendarSnapshot calendars) => BusyTime.ForDay(Sam, Monday, Rules(), calendars);

    [Fact]
    public void TheHourIsTheHouseholdsAndNotTheStandIn()
    {
        // A dinner hour nobody gave is FamilyDinner.Assumed, which no card should be timed by: no hour, no card.
        Assert.Equal(new FamilyDinner(new TimeOnly(18, 0), TimeSpan.FromMinutes(60)), DinnerAway.HourOf(Said()));
        Assert.Null(DinnerAway.HourOf(Assumed()));
        Assert.Null(DinnerAway.HourOf(null));
    }

    [Fact]
    public void NoHourSendsNoDinner()
    {
        var answer = DinnerAway.Judge(null, Zone, Monday, null, null);

        Assert.Null(answer.Dinner);
        Assert.Equal(DinnerJudgement.NoHour, answer.Judged);
    }

    [Fact]
    public void TonightsDinnerOutIsAway()
    {
        var hour = DinnerAway.HourOf(Said());
        var tonight = DinnerAway.Tonight(Week(DinnerChoice.EatOut(Monday, "Out for a birthday.")), Monday);

        Assert.Equal(DinnerKind.EatOut, tonight);
        Assert.False(DinnerAway.AsksTheCalendar(hour, tonight));
        var answer = DinnerAway.Judge(hour, Zone, Monday, tonight, null);
        Assert.Equal(new BeatDinner(new TimeOnly(18, 0), TimeSpan.FromMinutes(60), DinnerPresence.Away), answer.Dinner);
        Assert.Equal(DinnerJudgement.EatingOut, answer.Judged);
    }

    [Fact]
    public void SomethingOnTheirCalendarAcrossDinnerIsAway()
    {
        var hour = DinnerAway.HourOf(Said());
        var busy = SamsMonday(Calendars(sam: [OnMonday("Late meeting", 17, 19)]));

        Assert.True(DinnerAway.AsksTheCalendar(hour, DinnerKind.Leftovers));
        var answer = DinnerAway.Judge(hour, Zone, Monday, DinnerKind.Leftovers, busy);
        Assert.Equal(DinnerPresence.Away, answer.Dinner!.Away);
        Assert.Equal(DinnerJudgement.OnTheCalendar, answer.Judged);
    }

    [Fact]
    public void TheFamilyCalendarCountsAsTheMealPlannerCountsIt()
    {
        var busy = SamsMonday(Calendars(family: [OnMonday("Recital", 18, 20)]));

        Assert.Equal(DinnerJudgement.OnTheCalendar, DinnerAway.Judge(DinnerAway.HourOf(Said()), Zone, Monday, null, busy).Judged);
    }

    [Theory]
    [InlineData(16, 18)]
    [InlineData(19, 21)]
    public void SomethingThatOnlyTouchesTheHourIsHome(int from, int to)
    {
        var busy = SamsMonday(Calendars(sam: [OnMonday("Errand", from, to)]));
        var answer = DinnerAway.Judge(DinnerAway.HourOf(Said()), Zone, Monday, DinnerKind.Cooked, busy);

        Assert.Equal(DinnerPresence.Home, answer.Dinner!.Away);
        Assert.Equal(DinnerJudgement.Home, answer.Judged);
    }

    [Fact]
    public void AFreeEntryIsHome()
    {
        var busy = SamsMonday(Calendars(sam: [OnMonday("Maybe drinks", 17, 19, Availability.Free)]));

        Assert.Equal(DinnerJudgement.Home, DinnerAway.Judge(DinnerAway.HourOf(Said()), Zone, Monday, null, busy).Judged);
    }

    [Fact]
    public void AnUnreadCalendarIsNotAGuessOfAway()
    {
        // The meal planner fails closed (nothing free); a reminder fails quiet: no card on an evening nobody could read, and the
        // log says why.
        var unread = BusyTime.ForDay(Sam, Monday, Rules(), CalendarsWith(sam: CalendarRead.Unreadable("not shared")));
        var hour = DinnerAway.HourOf(Said());

        // Release E fix round: unread is its own word on the wire, so the wrist asks again while the hour lasts.
        var answer = DinnerAway.Judge(hour, Zone, Monday, null, unread);
        Assert.Equal(DinnerPresence.Unknown, answer.Dinner!.Away);
        Assert.Equal(DinnerJudgement.CalendarUnread, answer.Judged);
        Assert.Equal(DinnerJudgement.CalendarUnread, DinnerAway.Judge(hour, Zone, Monday, null, null).Judged);
    }

    [Fact]
    public void NoPlannedWeekIsNoDinnerKind()
    {
        Assert.Null(DinnerAway.Tonight(new MealWeekScreenRead.NoPlanYet(), Monday));
        Assert.Null(DinnerAway.Tonight(new MealWeekScreenRead.Unavailable("The saved week couldn’t be opened."), Monday));
        Assert.Null(DinnerAway.Tonight(null, Monday));
    }

    [Fact]
    public void ALongDinnerIsCutToWhatTheWireCarries()
    {
        var hour = new FamilyDinner(new TimeOnly(17, 0), TimeSpan.FromHours(7));

        Assert.Equal(BeatLimits.LongestDinner, DinnerAway.Judge(hour, Zone, Monday, DinnerKind.EatOut, null).Dinner!.Length);
    }

    [Fact]
    public void TheHourIsWholeMinutes()
    {
        var hour = new FamilyDinner(new TimeOnly(18, 15, 40), TimeSpan.FromMinutes(45));

        Assert.Equal(new TimeOnly(18, 15), DinnerAway.Judge(hour, Zone, Monday, DinnerKind.EatOut, null).Dinner!.At);
    }

    [Theory]
    [InlineData(23, 30, 0, 1800, 30)]
    [InlineData(23, 59, 0, 60, 1)]
    [InlineData(23, 59, 30, 30, 1)]
    [InlineData(23, 58, 30, 90, 1)]
    [InlineData(22, 0, 0, 7200, 120)]
    [InlineData(17, 0, 0, 25200, 360)]
    public void TheHourSentAlwaysEndsByMidnight(int hour, int minute, int second, int seconds, int sent)
    {
        // Release E fix round: the wire refuses an hour that ends after midnight. The household's rhythm can't run past it
        // (FamilyDinner refuses that), but cutting to whole minutes, the wire's longest and the one-minute floor could; the phone
        // cuts the length to the minutes left, so the answer always reads.
        var dinner = new FamilyDinner(new TimeOnly(hour, minute, second), TimeSpan.FromSeconds(seconds));

        var answer = DinnerAway.Judge(dinner, Zone, Monday, DinnerKind.EatOut, null).Dinner!;
        Assert.Equal(TimeSpan.FromMinutes(sent), answer.Length);
        Assert.True(answer.At.ToTimeSpan() + answer.Length <= TimeSpan.FromDays(1));
        Assert.True(BeatCodec.Decode(WatchIdentity.BeatDinnerPath, BeatCodec.Encode(new DinnerTonight(answer))).Accepted);
    }

    [Fact]
    public void AGatherThatFailedIsUnknownAndStillWellFormed()
    {
        // Release E fix round: any failure reading the setup, the week or the calendars answers "couldn't tell", never nothing,
        // with the hour when it was read and without it when it wasn't.
        var withHour = DinnerAway.Failed(DinnerAway.HourOf(Said()));
        Assert.Equal(new BeatDinner(new TimeOnly(18, 0), TimeSpan.FromMinutes(60), DinnerPresence.Unknown), withHour.Dinner);
        Assert.Equal(DinnerJudgement.Failed, withHour.Judged);
        Assert.Equal(new DinnerTonight(withHour.Dinner), withHour.Message);

        var withoutHour = DinnerAway.Failed(null);
        Assert.Null(withoutHour.Dinner);
        Assert.Equal(new DinnerTonight(null, Unread: true), withoutHour.Message);
        Assert.True(BeatCodec.Decode(WatchIdentity.BeatDinnerPath, BeatCodec.Encode(withoutHour.Message)).Accepted);

        // No hour given is not a failure: it says so, and the wrist lets its alarm go.
        Assert.Equal(new DinnerTonight(null), DinnerAway.Judge(null, Zone, Monday, null, null).Message);
    }
}
