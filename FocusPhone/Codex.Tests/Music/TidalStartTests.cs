using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// Phase 2, release 1: TIDAL signed in and played nothing, and the screen said nothing. A start is watched until it
/// plays or the patience runs out, each TIDAL failure has a plain sentence for the dog-ear and a word that crosses the
/// media session, and every start leaves one log line.
/// </summary>
public class TidalStartTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AStartThatIsPlayingAndMovingHasPlayed()
    {
        var watch = new TidalStartWatch(Start);

        Assert.Equal(TidalStartVerdict.Waiting, watch.Observe("IDLE", 0, Start.AddSeconds(2)));
        Assert.Equal(TidalStartVerdict.Playing, watch.Observe("PLAYING", 1.2, Start.AddSeconds(4)));
    }

    // PLAYING with the position stuck at zero is the engine saying it plays while nothing comes out.
    [Fact]
    public void PlayingWithAStillPositionIsNotYetPlaying()
    {
        var watch = new TidalStartWatch(Start);

        Assert.Equal(TidalStartVerdict.Waiting, watch.Observe("PLAYING", 0, Start.AddSeconds(5)));
        Assert.Equal(TidalStartVerdict.NeverStarted, watch.Observe("PLAYING", 0, Start + TidalStartWatch.Patience));
    }

    [Theory]
    [InlineData("IDLE")]
    [InlineData("STALLED")]
    [InlineData("NOT_PLAYING")]
    public void AStartStillNotPlayingAfterThePatienceNeverStarted(string state)
    {
        var watch = new TidalStartWatch(Start);

        Assert.Equal(TidalStartVerdict.Waiting, watch.Observe(state, 0, Start + TidalStartWatch.Patience - TimeSpan.FromSeconds(1)));
        Assert.Equal(TidalStartVerdict.NeverStarted, watch.Observe(state, 0, Start + TidalStartWatch.Patience));
    }

    [Theory]
    [InlineData("IDLE", true)]
    [InlineData("STALLED", true)]
    [InlineData("PLAYING", false)]
    [InlineData("NOT_PLAYING", false)]
    [InlineData(null, true)]
    public void TheEngineIsLoadingWhileIdleOrStalled(string? state, bool loading) =>
        Assert.Equal(loading, TidalEngine.IsLoading(state));

    [Theory]
    [InlineData("NotAllowed", TidalFailure.NotAllowed)]
    [InlineData("ContentNotAvailableForSubscription", TidalFailure.NotInPlan)]
    [InlineData("ContentNotAvailableInLocation", TidalFailure.NotInRegion)]
    [InlineData("MonthlyStreamQuotaExceeded", TidalFailure.QuotaUsed)]
    [InlineData("Network", TidalFailure.Network)]
    [InlineData("Retryable", TidalFailure.Retryable)]
    [InlineData("Unexpected", TidalFailure.Unexpected)]
    [InlineData("SomethingNew", TidalFailure.Unexpected)]
    [InlineData(null, TidalFailure.Unexpected)]
    public void EachTidalErrorHasItsFailure(string? eventName, TidalFailure failure) =>
        Assert.Equal(failure, TidalFailures.FromErrorName(eventName));

    [Fact]
    public void EveryFailureCrossesTheSessionAsAWordAndComesBack()
    {
        foreach (var failure in Enum.GetValues<TidalFailure>())
        {
            Assert.Equal(failure, TidalFailures.FromWord(TidalFailures.Word(failure)));
        }

        Assert.Null(TidalFailures.FromWord("Source error"));
        Assert.Null(TidalFailures.FromWord(null));
    }

    [Fact]
    public void EveryFailureHasASentenceWithNoDigitAndNoPlease()
    {
        foreach (var failure in Enum.GetValues<TidalFailure>())
        {
            var (title, body) = TidalFailures.Notice(failure);

            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.False(string.IsNullOrWhiteSpace(body));
            Assert.DoesNotContain("please", (title + body).ToLowerInvariant());
            Assert.DoesNotContain("'", title + body);
            Assert.False((title + body).Any(char.IsAsciiDigit));
        }
    }

    [Fact]
    public void TheLogLinesSayWhatHappenedAndCarryNoProductId()
    {
        Assert.Equal("TIDAL START played after 3 s, at 1 s of 200 s", TidalStartLine.Played(TimeSpan.FromSeconds(3.4), 1, 200, null));
        Assert.Equal("TIDAL START never started (engine STALLED)", TidalStartLine.NeverStarted("STALLED"));
        Assert.Equal("TIDAL START failed: not-allowed (code 2:4031)", TidalStartLine.Failed(TidalFailure.NotAllowed, "2:4031"));
        Assert.Equal("TIDAL START failed: another-device", TidalStartLine.Failed(TidalFailure.AnotherDevice, null));
    }
}
