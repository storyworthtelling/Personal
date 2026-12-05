using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// The session's heart (P14 D3, W-7.1.5, A24, A29): kept for the hand-back, watched for worrying exertion only when today's
/// answer carried zone limits, and an Ease off kept as a mark. With no limits there is nothing to judge against, so it never
/// says Ease off; with no readings (D3's strength sessions, before Health Services in D4) it holds nothing at all.
/// </summary>
public class SessionPulseTests
{
    [Fact]
    public void WithoutLimitsItKeepsTheHeartAndNeverSpeaks()
    {
        var pulse = new SessionPulse(null);

        for (var second = 0; second < 120; second += 5)
        {
            Assert.Null(pulse.Heard(new HeartReading(TimeSpan.FromSeconds(second), 220)));
        }

        Assert.False(pulse.Watches);
        Assert.Equal(24, pulse.Heart.Count);
        Assert.Empty(pulse.EaseOffs);
        Assert.Equal(220, pulse.Last);
    }

    [Fact]
    public void AboveTheMaximumForAMinuteItSaysEaseOffOnceAndKeepsTheMark()
    {
        var pulse = new SessionPulse(Limits);
        var said = new List<EaseOffReason>();

        for (var second = 0; second <= 90; second += 5)
        {
            if (pulse.Heard(new HeartReading(TimeSpan.FromSeconds(second), Limits.Maximum + 10)) is { } why)
            {
                said.Add(why);
            }
        }

        Assert.True(pulse.Watches);
        Assert.Equal([EaseOffReason.AboveMaximum], said);
        var mark = Assert.Single(pulse.EaseOffs);
        Assert.Equal(EaseOffReason.AboveMaximum, mark.Why);
        Assert.Equal(TimeSpan.FromSeconds(60), mark.At);
    }

    [Fact]
    public void NothingHeardHoldsNothing()
    {
        var pulse = new SessionPulse(Limits);
        pulse.RestBegan(TimeSpan.FromSeconds(40));
        pulse.RestEnded(TimeSpan.FromSeconds(85));

        Assert.Empty(pulse.Heart);
        Assert.Empty(pulse.EaseOffs);
        Assert.Null(pulse.Last);
    }
}
