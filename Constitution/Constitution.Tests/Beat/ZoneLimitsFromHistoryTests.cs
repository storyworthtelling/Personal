using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2, W-8.1.3 (A24): the zone limits worked out on the phone from the birthdate and the heart-rate history Constitution
/// keeps; only the limits travel. An age-predicted maximum (Tanaka's 208 − 0.7 × age), raised by any higher maximum the history
/// shows (a peak held for a minute, from a session with no Ease off, and with a birthdate never more than five beats above the
/// age's), and the five floors at the standard fractions of it. Invented birthdates and hearts.
/// </summary>
public class ZoneLimitsFromHistoryTests
{
    private static readonly DateOnly Today = new(2026, 3, 11);

    private static readonly DateOnly FortyYearsAgo = new(1986, 3, 11);

    private static KeptSession Kept(string id, params int[] readings) =>
        new(Today, Morning, false, Session(id, BeatTodayPlan.WorkoutId(Sam, Today, BeatKind.Run), Morning, 40, Heart(readings)));

    [Fact]
    public void TheMaximumIsTanakasForTheAge()
    {
        // 208 − 0.7 × 40 = 180.
        var limits = ZoneLimitsFromHistory.For(FortyYearsAgo, Today, []);

        Assert.Equal(180, limits!.Maximum);
        Assert.Equal([90, 108, 126, 144, 162], limits.Floors);
    }

    [Fact]
    public void TheAgeIsWholeYearsOnTheDay()
    {
        // The day before the fortieth birthday is still thirty-nine: 208 − 27.3 = 180.7, rounded to 181.
        Assert.Equal(181, ZoneLimitsFromHistory.For(FortyYearsAgo.AddDays(1), Today, [])!.Maximum);
    }

    // A heart rate held for so many seconds, a reading every five seconds as the fixtures take them.
    private static int[] Hold(int bpm, int seconds) => [.. Enumerable.Repeat(bpm, (seconds / 5) + 1)];

    private static KeptSession EasedOff(KeptSession kept) =>
        kept with { Session = kept.Session with { EaseOffs = [new EaseOffMark(TimeSpan.FromMinutes(1), EaseOffReason.AboveMaximum)] } };

    [Fact]
    public void AHigherMaximumHeldForAMinuteRaisesIt()
    {
        var limits = ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", [150, .. Hold(184, 60), 160])]);

        Assert.Equal(184, limits!.Maximum);
    }

    [Fact]
    public void ALowerHistoryNeverLowersIt()
    {
        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", [120, .. Hold(150, 120)])])!.Maximum);
    }

    [Fact]
    public void OneReadingAloneIsNotAPeak()
    {
        // A single spike between two ordinary readings is a sensor's slip, not the heart: a peak is held for a minute.
        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", 150, 220, 152)])!.Maximum);
        Assert.Equal(0, ZoneLimitsFromHistory.SustainedPeak(Kept("b", 150, 220, 152).Session));
    }

    [Fact]
    public void APeakHeldUnderAMinuteIsNotAPeak()
    {
        // Two readings in a row used to be enough, so every hard minute raised the next week's maximum a little more.
        var session = Kept("a", [150, .. Hold(195, 55), 152]);

        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [session])!.Maximum);
        Assert.Equal(152, ZoneLimitsFromHistory.SustainedPeak(session.Session));
    }

    [Fact]
    public void ThePeakIsTheHighestHeldForAMinute()
    {
        Assert.Equal(176, ZoneLimitsFromHistory.SustainedPeak(Kept("a", [140, .. Hold(176, 60), 190, 141]).Session));
        Assert.Equal(TimeSpan.FromSeconds(60), ZoneLimitsFromHistory.SustainedFor);
    }

    [Fact]
    public void TheRaiseFromHistoryIsCappedAboveTheAgesMaximum()
    {
        // 208 − 0.7 × 40 = 180; a peak far above it lifts the maximum no further than five beats.
        Assert.Equal(185, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", Hold(200, 180))])!.Maximum);
    }

    [Fact]
    public void ASensorLockedOnStepsCannotBecomeTheMaximum()
    {
        // At sixty, 208 − 42 = 166. An optical sensor that locks onto a runner's step cadence reads it as the heart for minutes
        // on end; with a birthdate, that lifts the maximum only to the cap.
        var sixtyYearsAgo = new DateOnly(1966, 3, 11);

        Assert.Equal(171, ZoneLimitsFromHistory.For(sixtyYearsAgo, Today, [Kept("a", Hold(178, 600))])!.Maximum);
    }

    [Fact]
    public void AnEaseOffSessionDoesNotLiftTheLimit()
    {
        // The session that set off Ease off is the one over the limit: counting its peak would raise the limit Ease off judged
        // against, so each warning would make the next one later.
        var eased = EasedOff(Kept("a", [150, .. Hold(184, 120), 160]));

        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [eased])!.Maximum);
        Assert.Equal(184, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [eased with { Session = eased.Session with { EaseOffs = [] } }])!.Maximum);
    }

    [Fact]
    public void HistoryAloneNeedsEnoughSessions()
    {
        Assert.Null(ZoneLimitsFromHistory.For(null, Today, [Kept("a", Hold(170, 60)), Kept("b", Hold(172, 60))]));

        var limits = ZoneLimitsFromHistory.For(null, Today, [Kept("a", Hold(170, 60)), Kept("b", Hold(172, 60)), Kept("c", Hold(168, 60))]);
        Assert.Equal(172, limits!.Maximum);
    }

    [Fact]
    public void HistoryAloneLeavesOutEaseOffSessions()
    {
        Assert.Null(ZoneLimitsFromHistory.For(null, Today, [Kept("a", Hold(170, 60)), Kept("b", Hold(172, 60)), EasedOff(Kept("c", Hold(190, 60)))]));
    }

    [Fact]
    public void NoBirthdateAndNoHistoryIsNoLimits()
    {
        Assert.Null(ZoneLimitsFromHistory.For(null, Today, []));
    }

    [Fact]
    public void AnAgeOutsideAnAdultsIsNoPrediction()
    {
        Assert.Null(ZoneLimitsFromHistory.For(Today.AddYears(-5), Today, []));
        Assert.Null(ZoneLimitsFromHistory.For(Today.AddDays(1), Today, []));
        Assert.Null(ZoneLimitsFromHistory.For(Today.AddYears(-130), Today, []));
    }

    [Fact]
    public void TheLimitsAreWhatTheCodecCarries()
    {
        var limits = ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", 200, 230, 240)])!;
        var workout = new BeatWorkout(BeatTodayPlan.WorkoutId(Sam, Today, BeatKind.Run), BeatKind.Run, TimeSpan.FromMinutes(30), 2, limits,
            [new BeatExercise("Easy run", 1, 0, TimeSpan.FromMinutes(30), TimeSpan.Zero, 0, 0)]);
        var today = new BeatToday(Today, workout, MorningChange.None);

        Assert.Equal(today, BeatCodec.Decode(today.Path, BeatCodec.Encode(today)).Message);
        Assert.True(limits.Maximum <= BeatLimits.HighestHeart);
    }

    [Fact]
    public void TheDecidedConstants()
    {
        Assert.Equal(208, ZoneLimitsFromHistory.TanakaIntercept);
        Assert.Equal(0.7, ZoneLimitsFromHistory.TanakaSlope);
        Assert.Equal([50, 60, 70, 80, 90], ZoneLimitsFromHistory.FloorPercents);
        Assert.Equal(3, ZoneLimitsFromHistory.HistoryAloneSessions);
        Assert.Equal((13, 100), (ZoneLimitsFromHistory.YoungestAge, ZoneLimitsFromHistory.OldestAge));
        Assert.Equal(5, ZoneLimitsFromHistory.HistoryRaiseCap);
        Assert.Equal(TimeSpan.FromSeconds(60), ZoneLimitsFromHistory.SustainedFor);
    }

    [Fact]
    public void ItTakesNoMoreThanItNeeds()
    {
        // The limits are the only output; nothing that says how old anyone is comes back out (A24).
        var method = typeof(ZoneLimitsFromHistory).GetMethod(nameof(ZoneLimitsFromHistory.For))!;

        Assert.Equal(typeof(ZoneLimits), Nullable.GetUnderlyingType(method.ReturnType) ?? method.ReturnType);
        Assert.Equal(["Floors", "Maximum"], typeof(ZoneLimits).GetProperties().Select(property => property.Name).Order());
    }
}
