using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class CrossfadeTests
{
    private static readonly CrossfadeSettings SixSeconds = new(6, AlbumsStraightThrough: true, Podcasts: false);

    private static Track Song(string id, string album = "Harbour Light", int number = 1, int disc = 1,
        string artist = "Wren Abbott", int seconds = 240, TrackAvailability availability = TrackAvailability.Local,
        string? source = null) =>
        new(id, "Song " + id, artist, album, artist, number, disc, "Folk", TimeSpan.FromSeconds(seconds),
            Availability: availability, SourceFileId: source);

    private static FadeSide Side(Track track) => FadeSide.Of(track);

    [Fact]
    public void OffMeansNoFade()
    {
        var off = SixSeconds with { Seconds = 0 };
        Assert.Null(Crossfade.Between(off, Side(Song("a")), Side(Song("b", album: "Other"))));
    }

    [Fact]
    public void TwoSongsFromDifferentAlbumsFadeForTheChosenLength()
    {
        var fade = Crossfade.Between(SixSeconds, Side(Song("a")), Side(Song("b", album: "Small Rain")));
        Assert.Equal(TimeSpan.FromSeconds(6), fade);
    }

    [Fact]
    public void AnAlbumInOrderPlaysStraightThrough()
    {
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a", number: 3)), Side(Song("b", number: 4))));
    }

    [Fact]
    public void TheNextDiscOfTheAlbumAlsoPlaysStraightThrough()
    {
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a", number: 12, disc: 1)), Side(Song("b", number: 1, disc: 2))));
    }

    [Fact]
    public void AnUntaggedDiscCountsAsTheFirst()
    {
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a", number: 2, disc: 0)), Side(Song("b", number: 3, disc: 1))));
    }

    [Fact]
    public void TheSameAlbumOutOfOrderFades()
    {
        // A shuffle that lands two songs of one album out of order is not an album played straight through.
        Assert.Equal(TimeSpan.FromSeconds(6),
            Crossfade.Between(SixSeconds, Side(Song("a", number: 5)), Side(Song("b", number: 2))));
    }

    [Fact]
    public void WithStraightThroughOffAnAlbumFadesToo()
    {
        var always = SixSeconds with { AlbumsStraightThrough = false };
        Assert.Equal(TimeSpan.FromSeconds(6),
            Crossfade.Between(always, Side(Song("a", number: 3)), Side(Song("b", number: 4))));
    }

    [Fact]
    public void TwoUnknownAlbumsAreNotOneAlbum()
    {
        Assert.Equal(TimeSpan.FromSeconds(6),
            Crossfade.Between(SixSeconds, Side(Song("a", album: "", number: 1)), Side(Song("b", album: "", number: 2))));
    }

    [Fact]
    public void TheSameAlbumNameByAnotherArtistIsAnotherAlbum()
    {
        Assert.Equal(TimeSpan.FromSeconds(6), Crossfade.Between(SixSeconds,
            Side(Song("a", album: "Greatest Hits", number: 3)),
            Side(Song("b", album: "Greatest Hits", number: 4, artist: "Ada Morrow"))));
    }

    [Fact]
    public void ThePartsOfOneFileNeverFade()
    {
        // A hidden track split from the file it shares: its two halves were one recording.
        Assert.Null(Crossfade.Between(SixSeconds with { AlbumsStraightThrough = false },
            Side(Song("a#1", source: "file")), Side(Song("a#2", source: "file", album: "Other"))));
    }

    [Fact]
    public void PodcastsNeverFadeUnlessTicked()
    {
        var episode = FadeSide.Episode(TimeSpan.FromMinutes(40));
        Assert.Null(Crossfade.Between(SixSeconds, episode, FadeSide.Episode(TimeSpan.FromMinutes(30))));
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a")), episode));
        Assert.Equal(TimeSpan.FromSeconds(6),
            Crossfade.Between(SixSeconds with { Podcasts = true }, episode, FadeSide.Episode(TimeSpan.FromMinutes(30))));
    }

    [Fact]
    public void AStreamedTrackNeverFades()
    {
        // TIDAL plays in its own session; the tail player can only reopen a Drive file or an episode.
        Assert.Null(Crossfade.Between(SixSeconds,
            Side(Song("tidal:1", availability: TrackAvailability.Streaming)), Side(Song("b", album: "Other"))));
        Assert.Null(Crossfade.Between(SixSeconds,
            Side(Song("a")), Side(Song("tidal:2", album: "Other", availability: TrackAvailability.Streaming))));
    }

    [Fact]
    public void SomethingScoreDoesNotKnowNeverFades()
    {
        Assert.Null(Crossfade.Between(SixSeconds, FadeSide.Unknown, Side(Song("b"))));
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a")), FadeSide.Unknown));
    }

    [Fact]
    public void AShortSongTakesAShorterFadeSoItStillCountsAsHeard()
    {
        // A fade ends the song early; kept under a tenth of either song, the listening log still counts it whole.
        var fade = Crossfade.Between(SixSeconds with { Seconds = 12 }, Side(Song("a", seconds: 100)), Side(Song("b", album: "Other")));
        Assert.Equal(TimeSpan.FromSeconds(8), fade);
    }

    [Fact]
    public void ASongTooShortForASecondOfFadeDoesNotFade()
    {
        Assert.Null(Crossfade.Between(SixSeconds, Side(Song("a", seconds: 10)), Side(Song("b", album: "Other"))));
    }

    [Fact]
    public void AnUnknownLengthDoesNotFade()
    {
        Assert.Null(Crossfade.Between(SixSeconds, FadeSide.Of(Song("a"), TimeSpan.Zero), Side(Song("b", album: "Other"))));
    }

    [Fact]
    public void AnEpisodeWhoseLengthIsNotKnownYetStillFadesIn()
    {
        var podcasts = SixSeconds with { Podcasts = true };
        Assert.Equal(TimeSpan.FromSeconds(6),
            Crossfade.Between(podcasts, FadeSide.Episode(TimeSpan.FromMinutes(40)), FadeSide.Episode(TimeSpan.Zero)));
    }

    [Fact]
    public void AShortNextSongHoldsTheFadeToo()
    {
        Assert.Equal(TimeSpan.FromSeconds(4), Crossfade.Between(SixSeconds with { Seconds = 12 },
            Side(Song("a", seconds: 300)), Side(Song("b", album: "Other", seconds: 50))));
    }

    [Fact]
    public void ThePlayersOwnLengthWinsOverTheTags()
    {
        // The tags can be wrong; the length the player measured is what the song actually ends at.
        var fade = Crossfade.Between(SixSeconds with { Seconds = 12 },
            FadeSide.Of(Song("a", seconds: 400), TimeSpan.FromSeconds(50)), Side(Song("b", album: "Other")));
        Assert.Equal(TimeSpan.FromSeconds(4), fade);
    }

    [Theory]
    [InlineData(0.0, 1.0, 0.0)]
    [InlineData(1.0, 0.0, 1.0)]
    public void TheFadeStartsWithTheOldSongAndEndsWithTheNew(double through, double outgoing, double incoming)
    {
        var (o, i) = Crossfade.Gains(through);
        Assert.Equal(outgoing, o, 3);
        Assert.Equal(incoming, i, 3);
    }

    [Fact]
    public void HalfwayBothAreAtEqualPower()
    {
        var (o, i) = Crossfade.Gains(0.5);
        Assert.Equal(o, i, 3);
        Assert.Equal(1.0, o * o + i * i, 3);
    }

    [Fact]
    public void GainsAreHeldInsideTheFade()
    {
        Assert.Equal((1.0, 0.0), Crossfade.Gains(-0.5));
        Assert.Equal((0.0, 1.0), Crossfade.Gains(2));
    }

    [Theory]
    [InlineData(-3, 0)]
    [InlineData(0, 0)]
    [InlineData(6, 6)]
    [InlineData(40, 12)]
    public void TheSettingIsHeldBetweenOffAndTwelve(int asked, int held)
    {
        Assert.Equal(held, CrossfadeSettings.Clamp(asked));
    }

    [Fact]
    public void TheDefaultIsOffWithAlbumsStraightThroughAndNoPodcasts()
    {
        Assert.Equal(new CrossfadeSettings(0, true, false), CrossfadeSettings.Default);
    }

    [Theory]
    [InlineData(0, "Crossfade off")]
    [InlineData(1, "Crossfade 1 second")]
    [InlineData(6, "Crossfade 6 seconds")]
    public void TheGroupsQuietLineSaysTheLength(int seconds, string line)
    {
        Assert.Equal(line, CrossfadeWords.Line(seconds));
    }

    [Theory]
    [InlineData(0, "Off")]
    [InlineData(6, "6 seconds")]
    public void TheSliderSaysWhereItIs(int seconds, string words)
    {
        Assert.Equal(words, CrossfadeWords.Slider(seconds));
    }
}
