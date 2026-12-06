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
        DinnerCard.Decide(dinner ?? AwayAtDinner, answered, now ?? At(18, 5), shownOn, sessionLive, allowed);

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
        Assert.Equal(DinnerVerdict.NoDinnerHour, DinnerCard.Decide(null, true, At(18, 5), null, false, true));
    }

    [Fact]
    public void NotificationsRefusedIsSaid()
    {
        Assert.Equal(DinnerVerdict.NotAllowed, Decide(allowed: false));
    }

    [Fact]
    public void TheFirstCheckIsTheDinnerHoursStart()
    {
        Assert.Equal(At(18), DinnerCard.NextCheck(AwayAtDinner, At(9), null));
    }

    [Fact]
    public void InsideTheHourTheCheckIsNow()
    {
        Assert.Equal(At(18, 20), DinnerCard.NextCheck(AwayAtDinner, At(18, 20), null));
    }

    [Fact]
    public void AfterTheHourOrOnceShownTheCheckIsTomorrow()
    {
        Assert.Equal(At(18, day: 15), DinnerCard.NextCheck(AwayAtDinner, At(19, 30), null));
        Assert.Equal(At(18, day: 15), DinnerCard.NextCheck(AwayAtDinner, At(18, 20), new DateOnly(2026, 3, 14)));
    }

    [Fact]
    public void NoDinnerHourMeansNoCheck()
    {
        Assert.Null(DinnerCard.NextCheck(null, At(9), null));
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
