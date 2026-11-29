using System.Text;
using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's answer to where an item is fetched from (P14 C2, W-6.1.2, A83): an owned track's Drive file, with its clip for a
/// hidden track; an episode's address; and never a streamed track's whereabouts, which play through the phone (A62).
/// </summary>
public class WaveSourcesTests
{
    private static SourceMessage Answer(string id, WaveLibrary? library = null) => WaveSources.Answer(new SourceAsk(id), library ?? Library());

    [Fact]
    public void AnOwnedTrackIsItsDriveFile()
    {
        Assert.Equal(new TrackSource(WaveIds.Track(FieldNotesFile), FieldNotesFile, TimeSpan.Zero, TimeSpan.Zero), Answer(WaveIds.Track(FieldNotesFile)));
    }

    [Fact]
    public void AHiddenTrackIsItsPartOfTheSharedFile()
    {
        Assert.Equal(
            new TrackSource(WaveIds.Track(HiddenId), LowTideFile, TimeSpan.FromSeconds(301), TimeSpan.FromSeconds(95)),
            Answer(WaveIds.Track(HiddenId)));
    }

    [Fact]
    public void AStreamedTrackPlaysThroughThePhone()
    {
        Assert.Equal(new NoSource(WaveIds.Track(HarborLightsId), SourceRefusal.Phone), Answer(WaveIds.Track(HarborLightsId)));
    }

    [Fact]
    public void NoStreamedTracksWhereaboutsEverCross()
    {
        // Every streamed track Score could hold, whatever its id looks like: the answer names no file, and the wire says
        // nothing of the service.
        Track[] streams =
        [
            HarborLights,
            HarborLights with { Id = "tidal:24680", Title = "Second" },
            HarborLights with { Id = "1LooksLikeADriveId", Title = "Third" },
        ];
        var library = new WaveLibrary(Shelf(saved: streams));

        foreach (var track in library.Tracks.Where(track => track.Availability == TrackAvailability.Streaming))
        {
            var answer = Answer(WaveIds.Track(track.Id), library);
            Assert.Equal(new NoSource(WaveIds.Track(track.Id), SourceRefusal.Phone), answer);
            var wire = Encoding.UTF8.GetString(SourceCodec.Encode(answer));
            Assert.DoesNotContain("tidal", wire, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(track.Id, wire, StringComparison.Ordinal);
        }
        Assert.Equal(3, library.Tracks.Count(track => track.Availability == TrackAvailability.Streaming));
    }

    [Fact]
    public void AnOwnedTrackWhoseIdIsNoDriveIdIsUnknown()
    {
        var odd = FieldNotes with { Id = "content://media/1", Title = "Odd" };

        Assert.Equal(new NoSource(WaveIds.Track(odd.Id), SourceRefusal.Unknown), Answer(WaveIds.Track(odd.Id), new WaveLibrary(Shelf(owned: [odd], saved: []))));
    }

    [Fact]
    public void AnEpisodeIsItsAudioAddress()
    {
        Assert.Equal(new EpisodeSource(WaveIds.Episode("lf-42"), "https://feeds.example.com/audio/lf-42.mp3"), Answer(WaveIds.Episode("lf-42")));
    }

    [Fact]
    public void AnEpisodeWithNoWebAddressIsUnknown()
    {
        var local = new Episode("lf-local", LongFieldFeed, "Local", T0, null, "file:///sdcard/podcasts/lf.mp3");

        Assert.Equal(new NoSource(WaveIds.Episode("lf-local"), SourceRefusal.Unknown),
            Answer(WaveIds.Episode("lf-local"), new WaveLibrary(Shelf(episodes: [local]))));
        Assert.Equal(new NoSource(WaveIds.Episode("lf-trailer"), SourceRefusal.Unknown), Answer(WaveIds.Episode("lf-trailer")));
    }

    [Fact]
    public void WhatTheLibraryDoesNotHoldIsUnknown()
    {
        Assert.Equal(new NoSource(WaveIds.Track(PulledId), SourceRefusal.Unknown), Answer(WaveIds.Track(PulledId)));
        Assert.Equal(new NoSource(WaveIds.Track("1Nowhere"), SourceRefusal.Unknown), Answer(WaveIds.Track("1Nowhere")));
    }

    [Fact]
    public void EveryAnswerReadsBackOnTheWire()
    {
        foreach (var id in new[] { WaveIds.Track(FieldNotesFile), WaveIds.Track(HiddenId), WaveIds.Track(HarborLightsId), WaveIds.Episode("lf-42"), WaveIds.Track("1Nowhere") })
        {
            var answer = Answer(id);
            Assert.Equal(answer, SourceCodec.Decode(answer.Path, SourceCodec.Encode(answer)).Message);
        }
    }
}
