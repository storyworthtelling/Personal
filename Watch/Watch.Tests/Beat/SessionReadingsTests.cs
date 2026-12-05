using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// The session's live readings (P14 D4, W-7.1.4, W-7.1.5): Health Services' heart rate, steps a minute and distance, on the
/// session's own clock. The heart goes to <see cref="SessionPulse"/>, so Ease off is judged as the readings come; cadence is
/// kept as its series for the hand-back; distance is the latest total. A reading of nothing (off the wrist) is no reading.
/// A gap in the heart is noticed once, and its end once, for the log; never a reading in either.
/// </summary>
public class SessionReadingsTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void TheHeartGoesToThePulseAndIsRoundedToAWholeBeat()
    {
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.HeartRate]);

        readings.Heart(S(5), 112.6);
        readings.Heart(S(10), 118.4);

        Assert.Equal([new HeartPoint(S(5), 113), new HeartPoint(S(10), 118)], readings.Pulse.Heart);
        Assert.Equal(118, readings.Pulse.Last);
    }

    [Fact]
    public void EaseOffIsSaidAsTheHeartComes()
    {
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.HeartRate]);
        var said = new List<EaseOffReason>();

        for (var second = 0; second <= 90; second += 5)
        {
            if (readings.Heart(S(second), Limits.Maximum + 8) is { } why)
            {
                said.Add(why);
            }
        }

        Assert.Equal([EaseOffReason.AboveMaximum], said);
        Assert.Single(readings.Pulse.EaseOffs);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void NothingIsNoHeart(double bpm)
    {
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.HeartRate]);

        Assert.Null(readings.Heart(S(5), bpm));
        Assert.Empty(readings.Pulse.Heart);
    }

    [Fact]
    public void CadenceIsKeptAsItsSeriesAndTheLastIsShown()
    {
        var readings = new SessionReadings(new SessionPulse(null), [HealthMetric.Cadence]);

        readings.Cadence(S(5), 161.4);
        readings.Cadence(S(10), 167.5);

        Assert.Equal([new CadencePoint(S(5), 161), new CadencePoint(S(10), 168)], readings.CadenceSeries);
        Assert.Equal(168, readings.LastCadence);
    }

    [Fact]
    public void StandingStillIsACadenceOfNothing()
    {
        var readings = new SessionReadings(new SessionPulse(null), [HealthMetric.Cadence]);

        readings.Cadence(S(5), 0);

        Assert.Equal(0, readings.LastCadence);
        Assert.Equal([new CadencePoint(S(5), 0)], readings.CadenceSeries);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void ACadenceThatIsntOneIsIgnored(double perMinute)
    {
        var readings = new SessionReadings(new SessionPulse(null), [HealthMetric.Cadence]);

        readings.Cadence(S(5), perMinute);

        Assert.Null(readings.LastCadence);
        Assert.Empty(readings.CadenceSeries);
    }

    [Fact]
    public void DistanceIsTheLatestTotalAndNeverGoesBack()
    {
        var readings = new SessionReadings(new SessionPulse(null), [HealthMetric.Distance]);

        readings.Distance(1204.6);
        readings.Distance(1180);
        Assert.Equal(1205, readings.Metres);

        readings.Distance(3612.2);
        Assert.Equal(3612, readings.Metres);
    }

    [Fact]
    public void NoDistanceIsNone()
    {
        var readings = new SessionReadings(new SessionPulse(null), [HealthMetric.Distance]);

        readings.Distance(double.NaN);
        readings.Distance(-4);

        Assert.Equal(0, readings.Metres);
        Assert.False(readings.HasDistance);
    }

    [Fact]
    public void AGapInTheHeartIsSaidOnceAndItsEndOnce()
    {
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.HeartRate]);
        readings.Heart(S(5), 110);

        Assert.Equal(ReadingGap.None, readings.Look(S(5) + SessionReadings.GapAfter));
        Assert.Equal(ReadingGap.Began, readings.Look(S(5) + SessionReadings.GapAfter + S(1)));
        Assert.Equal(ReadingGap.None, readings.Look(S(80)));

        readings.Heart(S(90), 112);
        Assert.Equal(ReadingGap.Ended, readings.Look(S(90)));
        Assert.Equal(ReadingGap.None, readings.Look(S(91)));
        Assert.Equal(1, readings.Gaps);
    }

    [Fact]
    public void TheFirstReadingIsGivenTimeToCome()
    {
        // Health Services takes a while to find the heart after Start: no gap is counted before the first reading's grace.
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.HeartRate]);

        Assert.Equal(ReadingGap.None, readings.Look(SessionReadings.GapAfter));
        Assert.Equal(ReadingGap.Began, readings.Look(SessionReadings.GapAfter + S(1)));
    }

    [Fact]
    public void AHeartNotAskedForHasNoGaps()
    {
        var readings = new SessionReadings(new SessionPulse(Limits), [HealthMetric.Distance]);

        Assert.Equal(ReadingGap.None, readings.Look(S(600)));
        Assert.Equal(0, readings.Gaps);
    }

    [Fact]
    public void TheGapIsTheDecidedOne()
    {
        Assert.Equal(TimeSpan.FromSeconds(30), SessionReadings.GapAfter);
    }
}
