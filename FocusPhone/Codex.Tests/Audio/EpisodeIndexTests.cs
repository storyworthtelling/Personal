using Codex.Domain.Audio;
using Xunit;

namespace Codex.Tests.Audio;

/// <summary>
/// The podcast queue page looked every queued episode up by walking the whole list, and handed the player its whole tail
/// again on every redraw. With a rule on, the queue is every unplayed episode, and Android ended Score for standing still
/// (log loop, week of 2026-12-27).
/// </summary>
public class EpisodeIndexTests
{
    private static Episode An(string id, bool playable = true) =>
        new(id, "feed", "Episode " + id, DateTimeOffset.UnixEpoch, TimeSpan.FromMinutes(20), playable ? $"https://example.com/{id}.mp3" : null);

    [Fact]
    public void QueuedIdsBecomeEpisodesInTheirOwnOrderAndOneThatIsGoneIsPassedOver()
    {
        var index = new EpisodeIndex([An("a"), An("b"), An("c")]);

        Assert.Equal(["c", "a"], index.InOrder(["c", "gone", "a"]).Select(episode => episode.Id));
        Assert.Null(index.Find("gone"));
    }

    [Fact]
    public void OnlyAnEpisodeWithAudioIsPlayable()
    {
        var index = new EpisodeIndex([An("a"), An("b", playable: false)]);

        Assert.True(index.IsPlayable("a"));
        Assert.False(index.IsPlayable("b"));
        Assert.False(index.IsPlayable("gone"));
    }

    [Fact]
    public void AnEpisodeListedTwiceIsTheFirst()
    {
        var first = An("a");

        Assert.Same(first, new EpisodeIndex([first, An("a")]).Find("a"));
    }

    [Theory]
    [InlineData("b", "c,d")]
    [InlineData("d", "")]
    [InlineData("gone", "a,b,c,d")]
    [InlineData(null, "a,b,c,d")]
    public void WhatComesNextIsWhatFollowsTheOnePlaying(string? playing, string expected) =>
        Assert.Equal(expected, string.Join(",", QueueTail.After(["a", "b", "c", "d"], playing)));

    [Fact]
    public void ThePlayersTailIsReplacedOnlyWhenItIsNotAlreadyRight()
    {
        Assert.False(QueueTail.Differs(["a", "b"], ["a", "b"]));
        Assert.False(QueueTail.Differs([], []));
        Assert.True(QueueTail.Differs(["a", "b"], ["b", "a"]));
        Assert.True(QueueTail.Differs(["a"], ["a", "b"]));
        Assert.True(QueueTail.Differs(["a", "b"], ["a"]));
    }
}
