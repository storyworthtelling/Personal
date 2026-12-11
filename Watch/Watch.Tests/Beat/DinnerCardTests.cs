using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// The eating-out card (P14 E2, W-9.1.3, A28): one silent card at the dinner hour, only when the phone judged the person away,
/// never during a session, once a day at most. The watch checks at the dinner hour's start, asks the phone then, and decides here;
/// the next check is worked out here too, so the alarm the head sets is always one this rule chose. All times are invented.
/// </summary>
public class DinnerCardTests
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(-5);

    private static DateTimeOffset At(int hour, int minute = 0, int day = 14) => new(2026, 3, day, hour, minute, 0, Offset);

    private static DinnerVerdict Decide(
        BeatDinner? dinner = null,
        bool answered = true,
        DateTimeOffset? now = null,
        DateOnly? shownOn = null,
        bool sessionLive = false,
        bool allowed = true) =>
        DinnerCard.Decide(answered ? new DinnerTonight(dinner ?? AwayAtDinner) : null, null, now ?? At(18, 5), shownOn, sessionLive, allowed);

    [Fact]
    public void AwayAtTheDinnerHourShowsTheCard()
    {
        Assert.Equal(DinnerVerdict.Show, Decide());
        Assert.Equal(DinnerVerdict.Show, Decide(now: At(18)));
        Assert.Equal(DinnerVerdict.Show, Decide(now: At(18, 59)));
    }

    [Fact]
    public void HomeAtDinnerShowsNothing()
    {
        Assert.Equal(DinnerVerdict.NotAway, Decide(HomeAtDinner));
    }

    [Fact]
    public void NeverDuringASession()
    {
        Assert.Equal(DinnerVerdict.InSession, Decide(sessionLive: true));
    }

    [Fact]
    public void OnceADayAtMost()
    {
        Assert.Equal(DinnerVerdict.AlreadyShown, Decide(shownOn: new DateOnly(2026, 3, 14)));
        Assert.Equal(DinnerVerdict.Show, Decide(shownOn: new DateOnly(2026, 3, 13)));
    }

    [Theory]
    [InlineData(17, 59)]
    [InlineData(19, 0)]
    [InlineData(23, 30)]
    public void OutsideTheDinnerHourShowsNothing(int hour, int minute)
    {
        Assert.Equal(DinnerVerdict.OutsideTheHour, Decide(now: At(hour, minute)));
    }

    [Fact]
    public void NoAnswerFromThePhoneShowsNothing()
    {
        // Without the phone's judgement there is no "away", and a guess would be a card on an evening at home.
        Assert.Equal(DinnerVerdict.NoAnswer, Decide(answered: false));
    }

    [Fact]
    public void APhoneWithNoDinnerHourShowsNothing()
    {
        Assert.Equal(DinnerVerdict.NoDinnerHour, DinnerCard.Decide(new DinnerTonight(null), AwayAtDinner, At(18, 5), null, false, true));
        Assert.True(DinnerCard.Cancels(new DinnerTonight(null)));
        Assert.False(DinnerCard.Cancels(new DinnerTonight(null, Unread: true)));
        Assert.False(DinnerCard.Cancels(null));
    }

    [Fact]
    public void AnEveningThePhoneCouldntReadIsUnknownAndShowsNothing()
    {
        // Release E fix round: an unread calendar is neither away nor home. No card, and the wrist asks again while the hour lasts.
        Assert.Equal(DinnerVerdict.Unknown, Decide(UnknownAtDinner));
        Assert.Equal(DinnerVerdict.OutsideTheHour, Decide(UnknownAtDinner, now: At(19, 5)));
    }

    [Fact]
    public void AnUnreadEveningWithNoHourIsTimedByTheHourTheAlarmCarried()
    {
        var unread = new DinnerTonight(null, Unread: true);

        Assert.Equal(DinnerVerdict.Unknown, DinnerCard.Decide(unread, AwayAtDinner, At(18, 5), null, false, true));
        Assert.Equal(DinnerVerdict.OutsideTheHour, DinnerCard.Decide(unread, AwayAtDinner, At(20), null, false, true));
        Assert.Equal(DinnerVerdict.Unknown, DinnerCard.Decide(unread, null, At(18, 5), null, false, true));

        // The hour that times the next check: the answer's, else (no answer, or an unread one) the carried one; none to cancel.
        Assert.Equal(HomeAtDinner, DinnerCard.Timing(new DinnerTonight(HomeAtDinner), AwayAtDinner));
        Assert.Equal(AwayAtDinner, DinnerCard.Timing(unread, AwayAtDinner));
        Assert.Equal(AwayAtDinner, DinnerCard.Timing(null, AwayAtDinner));
        Assert.Null(DinnerCard.Timing(new DinnerTonight(null), AwayAtDinner));
        Assert.Null(DinnerCard.Timing(null, null));
    }

    [Fact]
    public void AnUnknownEveningIsAskedAgainAFewTimesSpacedThroughTheHour()
    {
        // At most MaxReAsks re-asks, spaced so they reach across the hour: for an hour, every quarter; for three, every 45 minutes.
        Assert.Equal(3, DinnerCard.MaxReAsks);
        Assert.Equal(TimeSpan.FromMinutes(15), DinnerCard.ReAskAfter(AwayAtDinner));
        var long3 = AwayAtDinner with { Length = TimeSpan.FromHours(3) };
        Assert.Equal(TimeSpan.FromMinutes(45), DinnerCard.ReAskAfter(long3));
        var short20 = AwayAtDinner with { Length = TimeSpan.FromMinutes(20) };
        Assert.Equal(DinnerCard.Retry, DinnerCard.ReAskAfter(short20));

        var asks = new List<DateTimeOffset>();
        var now = At(18);
        while (DinnerCard.After(DinnerVerdict.Unknown, UnknownAtDinner, now) is { } next && next.Day == 14)
        {
            asks.Add(next);
            now = next;
        }
        Assert.Equal([At(18, 15), At(18, 30), At(18, 45)], asks);
        Assert.Equal(At(18, day: 15), DinnerCard.After(DinnerVerdict.Unknown, UnknownAtDinner, At(18, 45)));
    }

    [Fact]
    public void TheAlarmsWindowStaysInsideTheHour()
    {
        // Release E fix round: a bounded window in place of an inexact alarm, so a short hour isn't slept through; ten minutes is
        // the shortest Android 12 keeps to, cut to what is left of the hour, and never under a minute.
        Assert.Equal(TimeSpan.FromMinutes(10), DinnerCard.AlarmWindow(At(18), AwayAtDinner));
        Assert.Equal(TimeSpan.FromMinutes(5), DinnerCard.AlarmWindow(At(18, 55), AwayAtDinner));
        Assert.Equal(TimeSpan.FromMinutes(1), DinnerCard.AlarmWindow(At(19, 30), AwayAtDinner));
        Assert.Equal(TimeSpan.FromMinutes(4), DinnerCard.AlarmWindow(At(18), AwayAtDinner with { Length = TimeSpan.FromMinutes(4) }));
    }

    [Fact]
    public void NotificationsRefusedIsSaid()
    {
        Assert.Equal(DinnerVerdict.NotAllowed, Decide(allowed: false));
    }

    [Theory]
    [InlineData(DinnerVerdict.Show)]
    [InlineData(DinnerVerdict.NotAway)]
    [InlineData(DinnerVerdict.AlreadyShown)]
    [InlineData(DinnerVerdict.NotAllowed)]
    public void ASettledEveningChecksAgainTomorrow(DinnerVerdict verdict)
    {
        Assert.Equal(At(18, day: 15), DinnerCard.After(verdict, AwayAtDinner, At(18, 5)));
    }

    [Theory]
    [InlineData(DinnerVerdict.InSession)]
    [InlineData(DinnerVerdict.NoAnswer)]
    public void ASessionOrASilentPhoneIsAskedAgainWhileTheHourLasts(DinnerVerdict verdict)
    {
        Assert.Equal(At(18, 5) + DinnerCard.Retry, DinnerCard.After(verdict, AwayAtDinner, At(18, 5)));

        // Too late in the hour for another try: tomorrow.
        Assert.Equal(At(18, day: 15), DinnerCard.After(verdict, AwayAtDinner, At(18, 50)));
    }

    [Fact]
    public void AnAlarmThatCameEarlyChecksAtTheHour()
    {
        Assert.Equal(At(18), DinnerCard.After(DinnerVerdict.OutsideTheHour, AwayAtDinner, At(17, 55)));
        Assert.Equal(At(18, day: 15), DinnerCard.After(DinnerVerdict.OutsideTheHour, AwayAtDinner, At(21)));
    }

    [Fact]
    public void WithNoDinnerHourNothingIsScheduled()
    {
        Assert.Null(DinnerCard.After(DinnerVerdict.NoDinnerHour, null, At(18, 5)));
        Assert.Null(DinnerCard.After(DinnerVerdict.NoAnswer, null, At(18, 5)));
    }

    [Fact]
    public void TheRetryIsAQuarterOfAnHour()
    {
        Assert.Equal(TimeSpan.FromMinutes(15), DinnerCard.Retry);
    }
}
