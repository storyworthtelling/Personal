using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// Phase 2, release 1: a stream could sign in and play nothing, and the screen said nothing. A start is watched until it
/// plays or the patience runs out, each failure has a plain sentence for the dog-ear and a word that crosses the
/// media session, and every start leaves one log line.
/// </summary>
public class StreamStartTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 12, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AStartThatIsPlayingAndMovingHasPlayed()
    {
        var watch = new StreamStartWatch(Start);

        Assert.Equal(StreamStartVerdict.Waiting, watch.Observe(StreamEngineState.Loading, 0, Start.AddSeconds(2)));
        Assert.Equal(StreamStartVerdict.Playing, watch.Observe(StreamEngineState.Playing, 1.2, Start.AddSeconds(4)));
    }

    // PLAYING with the position stuck at zero is the engine saying it plays while nothing comes out.
    [Fact]
    public void PlayingWithAStillPositionIsNotYetPlaying()
    {
        var watch = new StreamStartWatch(Start);

        Assert.Equal(StreamStartVerdict.Waiting, watch.Observe(StreamEngineState.Playing, 0, Start.AddSeconds(5)));
        Assert.Equal(StreamStartVerdict.NeverStarted, watch.Observe(StreamEngineState.Playing, 0, Start + StreamStartWatch.Patience));
    }

    [Theory]
    [InlineData(StreamEngineState.Loading)]
    [InlineData(StreamEngineState.Paused)]
    public void AStartStillNotPlayingAfterThePatienceNeverStarted(StreamEngineState state)
    {
        var watch = new StreamStartWatch(Start);

        Assert.Equal(StreamStartVerdict.Waiting, watch.Observe(state, 0, Start + StreamStartWatch.Patience - TimeSpan.FromSeconds(1)));
        Assert.Equal(StreamStartVerdict.NeverStarted, watch.Observe(state, 0, Start + StreamStartWatch.Patience));
    }

    [Fact]
    public void EveryFailureCrossesTheSessionAsAWordAndComesBack()
    {
        foreach (var failure in Enum.GetValues<StreamFailure>())
        {
            Assert.Equal(failure, StreamFailures.FromWord(StreamFailures.Word(failure)));
        }

        Assert.Null(StreamFailures.FromWord("Source error"));
        Assert.Null(StreamFailures.FromWord(null));
    }

    [Fact]
    public void EveryFailureHasASentenceWithNoDigitAndNoPlease()
    {
        foreach (var failure in Enum.GetValues<StreamFailure>())
        {
            var (title, body) = StreamFailures.Notice(failure, "Apple Music");

            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.False(string.IsNullOrWhiteSpace(body));
            Assert.DoesNotContain("please", (title + body).ToLowerInvariant());
            Assert.DoesNotContain("'", title + body);
            Assert.False((title + body).Any(char.IsAsciiDigit));
            Assert.DoesNotContain("TIDAL", title + body);
        }
    }

    [Fact]
    public void TheLogLinesSayWhatHappenedAndCarryNoProductId()
    {
        Assert.Equal("TIDAL START played after 3 s, at 1 s of 200 s", StreamStartLine.Played("TIDAL", TimeSpan.FromSeconds(3.4), 1, 200, null));
        Assert.Equal("TIDAL START never started (engine STALLED)", StreamStartLine.NeverStarted("TIDAL", "STALLED"));
        Assert.Equal("TIDAL START failed: not-allowed (code 2:4031)", StreamStartLine.Failed("TIDAL", StreamFailure.NotAllowed, "2:4031"));
        Assert.Equal("TIDAL START failed: another-device", StreamStartLine.Failed("TIDAL", StreamFailure.AnotherDevice, null));
    }

    [Fact]
    public void ASlowerPlayerIsGivenLonger()
    {
        var start = new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);
        var watch = new StreamStartWatch(start, StreamStartWatch.Patience * 2);

        Assert.Equal(StreamStartVerdict.Waiting, watch.Observe(StreamEngineState.Loading, 0, start + StreamStartWatch.Patience));
        Assert.Equal(StreamStartVerdict.NeverStarted, watch.Observe(StreamEngineState.Loading, 0, start + (StreamStartWatch.Patience * 2)));
    }
}
