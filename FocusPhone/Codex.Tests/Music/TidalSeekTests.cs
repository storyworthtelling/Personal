using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class TidalSeekTests
{
    // What Media3 hands a seek with nowhere to go (Skip on the last song) and one that names no position.
    private const int NoTrack = -1;
    private const long NoPosition = long.MinValue + 1;

    [Fact]
    public void ASkipWithNowhereToGoDoesNothing() =>
        Assert.Equal(TidalSeek.Nowhere, TidalSeek.To(NoTrack, NoPosition, current: 1, count: 2));

    [Fact]
    public void ATrackPastTheEndOfTheQueueDoesNothing() =>
        Assert.Equal(TidalSeek.Nowhere, TidalSeek.To(2, 0, current: 1, count: 2));

    [Fact]
    public void TheScrubberMovesWithinTheSong()
    {
        var seek = TidalSeek.To(1, 42_000, current: 1, count: 2);

        Assert.Equal(new TidalSeek(1, 42_000, ChangesTrack: false), seek);
    }

    [Fact]
    public void ASkipStartsTheOtherSongFromItsBeginning()
    {
        var seek = TidalSeek.To(1, NoPosition, current: 0, count: 2);

        Assert.Equal(new TidalSeek(1, 0, ChangesTrack: true), seek);
    }

    [Theory]
    [InlineData(0, 3, 1)]
    [InlineData(1, 3, 2)]
    [InlineData(2, 3, null)]
    [InlineData(0, 1, null)]
    public void ASongsEndGoesToTheNextUntilTheQueueRunsOut(int current, int count, int? next) =>
        Assert.Equal(next, TidalSeek.AfterEnd(current, count));
}
