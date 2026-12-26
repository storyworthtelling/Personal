using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Score follows a player that stops for a call, and isn't fooled by word that is older than the last tap.</summary>
public class PlaybackWishTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    private static PlaybackWish Sounding()
    {
        var wish = new PlaybackWish();
        wish.Load();
        wish.Ask(play: true, Now);
        Assert.Null(wish.Observe(StreamEngineState.Playing, Now.AddSeconds(3)));
        return wish;
    }

    [Fact]
    public void APlayerThatStopsForACallAndStartsAgainIsFollowed()
    {
        var wish = Sounding();

        Assert.False(wish.Observe(StreamEngineState.Paused, Now.AddSeconds(10)));
        Assert.False(wish.Playing);
        Assert.Null(wish.Observe(StreamEngineState.Paused, Now.AddSeconds(11)));
        Assert.True(wish.Observe(StreamEngineState.Playing, Now.AddSeconds(40)));
    }

    [Fact]
    public void WordOlderThanTheTapIsPassedOver()
    {
        var wish = Sounding();
        wish.Ask(play: false, Now.AddSeconds(10));

        Assert.Null(wish.Observe(StreamEngineState.Playing, Now.AddSeconds(10.5)));
        Assert.Null(wish.Observe(StreamEngineState.Paused, Now.AddSeconds(11)));
        Assert.False(wish.Playing);
    }

    [Fact]
    public void ASongThatHasntSoundedYetIsntPaused()
    {
        var wish = Sounding();
        wish.Load();

        Assert.Null(wish.Observe(StreamEngineState.Paused, Now.AddMinutes(4)));
        Assert.Null(wish.Observe(StreamEngineState.Loading, Now.AddMinutes(4)));
        Assert.True(wish.Playing);
    }
}
