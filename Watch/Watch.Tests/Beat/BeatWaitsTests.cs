using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// How long the wrist waits on each step of Beat's exchange (P14 D3): finding the phone is local and quick; today's answer
/// is one read of Constitution's saved week; a kept answer waits for Constitution to store the session, so longer.
/// </summary>
public class BeatWaitsTests
{
    [Fact]
    public void EveryStepIsBoundedAndTheKeptAnswerWaitsLongest()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), BeatWaits.Find);
        Assert.Equal(TimeSpan.FromSeconds(10), BeatWaits.Deliver);
        Assert.Equal(TimeSpan.FromSeconds(20), BeatWaits.Today);
        Assert.Equal(TimeSpan.FromSeconds(30), BeatWaits.Kept);
        Assert.True(BeatWaits.Kept > BeatWaits.Today);
        Assert.Equal(TimeSpan.FromMilliseconds(250), BeatWaits.Ticker);

        // The dinner hour's check lives inside a receiver: under the ten seconds a receiver is given to finish.
        Assert.Equal(TimeSpan.FromSeconds(9), BeatWaits.DinnerCheck);
        Assert.True(BeatWaits.DinnerCheck < TimeSpan.FromSeconds(10));
    }
}
