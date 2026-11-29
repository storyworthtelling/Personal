using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// The small square of art (A55, P14 C2): Score's own precedence (the owner's override, else the track's own art; a show's
/// art for an episode), and an answer only for a JPEG that fits one message.
/// </summary>
public class ArtRelayTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0xFF, 0xD9];

    private static string? Picture(string id, Func<string, string?>? overrides = null, Func<string, string?>? shows = null) =>
        ArtRelay.PictureFor(new ArtAsk(id), Library(), overrides ?? (key => null), shows ?? (feed => null));

    [Fact]
    public void ATracksOwnArtIsUsed()
    {
        Assert.Equal("/data/art/low-country.jpg", Picture(WaveIds.Track(FieldNotesFile)));
    }

    [Fact]
    public void TheOwnersOverrideForTheAlbumComesFirst()
    {
        var album = ArtworkOverrides.AlbumKey(FieldNotes);

        Assert.Equal("/data/art/chosen.jpg", Picture(WaveIds.Track(FieldNotesFile), key => key == album ? "/data/art/chosen.jpg" : null));
        Assert.Equal("/data/art/chosen.jpg", Picture(WaveIds.Track(LowTideFile), key => key == album ? "/data/art/chosen.jpg" : null));
    }

    [Fact]
    public void ATrackWithNoArtHasNone()
    {
        Assert.Null(Picture(WaveIds.Track(LowTideFile)));
    }

    [Fact]
    public void AnEpisodeTakesItsShowsArt()
    {
        Assert.Equal("/data/shows/long-field.jpg", Picture(WaveIds.Episode("lf-42"), shows: feed => feed == LongFieldFeed ? "/data/shows/long-field.jpg" : null));
        Assert.Null(Picture(WaveIds.Episode("ks-bread"), shows: feed => feed == LongFieldFeed ? "/data/shows/long-field.jpg" : null));
    }

    [Fact]
    public void WhatTheLibraryDoesNotHoldHasNoArt()
    {
        Assert.Null(Picture(WaveIds.Track(PulledId)));
    }

    [Fact]
    public void OnlyAJpegThatFitsIsAnswered()
    {
        var ask = new ArtAsk(WaveIds.Track(FieldNotesFile));

        Assert.Equal(Jpeg, ArtRelay.Answer(ask, Jpeg)!.Jpeg);
        Assert.Equal(ask.Id, ArtRelay.Answer(ask, Jpeg)!.Id);
        Assert.Null(ArtRelay.Answer(ask, null));
        Assert.Null(ArtRelay.Answer(ask, [0x89, 0x50, 0x4E, 0x47]));
        Assert.Null(ArtRelay.Answer(ask, [.. Jpeg, .. new byte[WaveLimits.ArtBytes]]));
    }
}
