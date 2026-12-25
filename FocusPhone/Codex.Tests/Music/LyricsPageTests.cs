using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>How the turned-over clipping sets each line (the Score card's approved board 1).</summary>
public class LyricsPageTests
{
    private static Lyrics Song() => new(
    [
        new LyricLine(TimeSpan.FromSeconds(10), "The keeper climbs at half past four"),
        new LyricLine(TimeSpan.FromSeconds(14), "and counts the boats along the shore"),
        new LyricLine(TimeSpan.FromSeconds(18), "Harbour light, hold steady now"),
        new LyricLine(TimeSpan.FromSeconds(22), "the tide is turning anyhow"),
        new LyricLine(TimeSpan.FromSeconds(26), ""),
        new LyricLine(TimeSpan.FromSeconds(40), "I left a lamp in every room"),
        new LyricLine(TimeSpan.FromSeconds(44), "so you could find your way back soon"),
        new LyricLine(TimeSpan.FromSeconds(48), "Harbour light, hold steady now"),
    ], Timed: true);

    [Fact]
    public void TheLinesBeforeTheSungOneFadeAndItIsTheOneInTheBand()
    {
        var song = Song();

        Assert.Equal(LyricLook.Sung, LyricsPage.Look(song, 0, lit: 2));
        Assert.Equal(LyricLook.Sung, LyricsPage.Look(song, 1, lit: 2));
        Assert.Equal(LyricLook.Now, LyricsPage.Look(song, 2, lit: 2));
    }

    [Fact]
    public void TheNextFourAreInFullInkAndTheRestFade()
    {
        var song = Song();

        foreach (var i in new[] { 3, 4, 5, 6 })
        {
            Assert.Equal(LyricLook.Coming, LyricsPage.Look(song, i, lit: 2));
        }

        Assert.Equal(LyricLook.Far, LyricsPage.Look(song, 7, lit: 2));
    }

    [Fact]
    public void BeforeTheFirstWordTheOpeningLinesAreComing()
    {
        var song = Song();

        Assert.Equal(LyricLook.Coming, LyricsPage.Look(song, 0, lit: -1));
        Assert.Equal(LyricLook.Coming, LyricsPage.Look(song, 3, lit: -1));
        Assert.Equal(LyricLook.Far, LyricsPage.Look(song, 4, lit: -1));
    }

    [Fact]
    public void UntimedWordsAreAllPlain()
    {
        var words = LrcParser.Parse(null, "one\n\ntwo");

        Assert.All(Enumerable.Range(0, words.Lines.Count), i => Assert.Equal(LyricLook.Plain, LyricsPage.Look(words, i, lit: -1)));
    }

    [Fact]
    public void AnInstrumentalIsThreeQuietDotsOnlyWhenTimed()
    {
        var song = Song();

        Assert.True(LyricsPage.IsRest(song, 4));
        Assert.Equal("· · ·", LyricsPage.Words(song, 4));
        Assert.False(LyricsPage.IsRest(song, 3));
        Assert.Equal("the tide is turning anyhow", LyricsPage.Words(song, 3));

        var untimed = LrcParser.Parse(null, "one\n\ntwo");
        Assert.False(LyricsPage.IsRest(untimed, 1));
        Assert.Equal(string.Empty, LyricsPage.Words(untimed, 1));
    }

    [Fact]
    public void ATapOnATimedLineGoesToItAndUntimedWordsGoNowhere()
    {
        Assert.Equal(TimeSpan.FromSeconds(40), LyricsPage.GoTo(Song(), 5));
        Assert.Null(LyricsPage.GoTo(LrcParser.Parse(null, "one\ntwo"), 1));
        Assert.Null(LyricsPage.GoTo(Song(), 99));
    }

    [Fact]
    public void TheWordsOpenOnANewSongOnlyWhenItHasThemAndTheyWereLastShown()
    {
        Assert.True(LyricsPage.OpensOnWords(rememberedWords: true, Song()));
        Assert.False(LyricsPage.OpensOnWords(rememberedWords: false, Song()));
        Assert.False(LyricsPage.OpensOnWords(rememberedWords: true, Lyrics.None));
    }
}
