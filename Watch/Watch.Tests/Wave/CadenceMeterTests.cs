using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Steps a minute from the watch's own step counter (A85): its running count and when each came, over the last few seconds; a
/// count that stops coming is standing still, and a count that goes back (the watch restarted) starts again.
/// </summary>
public class CadenceMeterTests
{
    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    // Steps at a steady rate, one reading a second, from a count and a time. A whole count a second is rounded, so the rates
    // used are ones whose ten seconds come to a whole count.
    private static void Walk(CadenceMeter meter, long from, int stepsPerMinute, double start, double seconds)
    {
        for (var second = 0; second <= seconds; second++)
        {
            meter.Add(from + (long)Math.Round(stepsPerMinute * second / 60.0), S(start + second));
        }
    }

    [Fact]
    public void ItNeedsAFewSecondsFirst()
    {
        var meter = new CadenceMeter();
        meter.Add(1000, S(0));
        meter.Add(1006, S(3));

        Assert.Null(meter.StepsPerMinute(S(3)));
    }

    [Fact]
    public void ItCountsStepsAMinute()
    {
        var meter = new CadenceMeter();
        Walk(meter, 1000, 150, 0, 12);

        Assert.Equal(150, meter.StepsPerMinute(S(12)));
    }

    [Fact]
    public void OnlyTheLastFewSecondsCount()
    {
        var meter = new CadenceMeter();
        Walk(meter, 1000, 96, 0, 30);
        Walk(meter, 1048, 162, 30, 20);

        Assert.Equal(162, meter.StepsPerMinute(S(50)));
        Assert.Equal(TimeSpan.FromSeconds(10), CadenceMeter.Window);
    }

    [Fact]
    public void StepsThatStopComingAreStandingStill()
    {
        var meter = new CadenceMeter();
        Walk(meter, 1000, 120, 0, 12);

        Assert.Equal(0, meter.StepsPerMinute(S(12) + CadenceMeter.Stale + S(1)));
    }

    [Fact]
    public void ACountThatGoesBackStartsAgain()
    {
        var meter = new CadenceMeter();
        Walk(meter, 5000, 120, 0, 12);
        meter.Add(3, S(13));

        Assert.Null(meter.StepsPerMinute(S(13)));
        Walk(meter, 3, 102, 13, 12);
        Assert.Equal(102, meter.StepsPerMinute(S(25)));
    }

    [Fact]
    public void ClearedItKnowsNothing()
    {
        var meter = new CadenceMeter();
        Walk(meter, 1000, 120, 0, 12);
        meter.Clear();

        Assert.Null(meter.StepsPerMinute(S(12)));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, Gait.Still)]
    [InlineData(59, Gait.Still)]
    [InlineData(60, Gait.Walking)]
    [InlineData(139, Gait.Walking)]
    [InlineData(140, Gait.Running)]
    [InlineData(190, Gait.Running)]
    public void AGaitIsReadFromTheCadence(int? stepsPerMinute, Gait? gait)
    {
        Assert.Equal(gait, Gaits.Of(stepsPerMinute));
    }

    [Fact]
    public void OnlyWalkingAndRunningAreGaits()
    {
        // A85: release C reads walking and running; strength, cycling and rowing are release D's.
        Assert.Equal([Gait.Still, Gait.Walking, Gait.Running], Enum.GetValues<Gait>());
    }
}
