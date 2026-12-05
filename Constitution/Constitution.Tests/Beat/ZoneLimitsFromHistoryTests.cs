using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2, W-8.1.3 (A24): the zone limits worked out on the phone from the birthdate and the heart-rate history Constitution
/// keeps; only the limits travel. An age-predicted maximum (Tanaka's 208 − 0.7 × age), raised by any higher maximum the history
/// shows, and the five floors at the standard fractions of it. Invented birthdates and hearts.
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

    [Fact]
    public void AHigherMaximumInTheHistoryRaisesIt()
    {
        var limits = ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", 150, 186, 188, 160)]);

        Assert.Equal(186, limits!.Maximum);
    }

    [Fact]
    public void ALowerHistoryNeverLowersIt()
    {
        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", 120, 140, 150)])!.Maximum);
    }

    [Fact]
    public void OneReadingAloneIsNotAPeak()
    {
        // A single spike between two ordinary readings is a sensor's slip, not the heart: a peak is held across two readings.
        Assert.Equal(180, ZoneLimitsFromHistory.For(FortyYearsAgo, Today, [Kept("a", 150, 220, 152)])!.Maximum);
        Assert.Equal(152, ZoneLimitsFromHistory.SustainedPeak(Kept("b", 150, 220, 152).Session));
    }

    [Fact]
    public void HistoryAloneNeedsEnoughSessions()
    {
        Assert.Null(ZoneLimitsFromHistory.For(null, Today, [Kept("a", 170, 175), Kept("b", 172, 174)]));

        var limits = ZoneLimitsFromHistory.For(null, Today, [Kept("a", 170, 175), Kept("b", 172, 174), Kept("c", 168, 171)]);
        Assert.Equal(172, limits!.Maximum);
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
