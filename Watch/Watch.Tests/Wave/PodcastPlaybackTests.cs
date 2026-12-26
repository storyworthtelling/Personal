using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Podcasts on the wrist (P14 C4, W-6.1.3, A18): an episode plays at the phone's speed and skip-silence, a show's own where
/// the owner set one apart, and starts from its resume point in the shared queue unless it was all but finished. Music plays
/// as it came.
/// </summary>
public class PodcastPlaybackTests
{
    private static readonly WaveSettings Settings = new(1200, SkipSilence: true, [new ShowSettings(LongField, 1500, false)], false, []);

    [Fact]
    public void MusicAlwaysPlaysAsRecorded()
    {
        // Owner's ruling, Dec 2026: speed is a podcast's alone, whatever rate a start carried.
        Assert.Equal(new WristSpeed(PlaybackRate.Recorded, false), PodcastPlayback.For(WaveMedium.Music, null, Settings, 1500));
        Assert.Equal(new WristSpeed(PlaybackRate.Recorded, false), PodcastPlayback.For(WaveMedium.Music, null, null, 1500));
    }

    [Fact]
    public void AShowsOwnSettingsWin()
    {
        Assert.Equal(new WristSpeed(1500, false), PodcastPlayback.For(WaveMedium.Podcast, LongField, Settings, PlaybackRate.Recorded));
    }

    [Fact]
    public void AnotherShowTakesTheDefault()
    {
        Assert.Equal(new WristSpeed(1200, true), PodcastPlayback.For(WaveMedium.Podcast, KitchenScience, Settings, PlaybackRate.Recorded));
    }

    [Fact]
    public void NoSettingsYetKeepsTheRate()
    {
        Assert.Equal(new WristSpeed(1300, false), PodcastPlayback.For(WaveMedium.Podcast, LongField, null, 1300));
    }

    [Fact]
    public void TheRateStaysInBounds()
    {
        Assert.Equal(WaveLimits.FastestRate, PodcastPlayback.For(WaveMedium.Podcast, null, null, 9000).Rate);
        Assert.Equal(WaveLimits.SlowestRate, PodcastPlayback.For(WaveMedium.Podcast, null, null, 0).Rate);
    }

    [Fact]
    public void AResumePointIsKept()
    {
        Assert.Equal(TimeSpan.FromMinutes(14), PodcastPlayback.ResumeFrom(TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(52)));
    }

    [Fact]
    public void NearlyFinishedStartsAgain()
    {
        var length = TimeSpan.FromMinutes(52);

        Assert.Equal(TimeSpan.Zero, PodcastPlayback.ResumeFrom(length - PodcastPlayback.Finished, length));
        Assert.Equal(length - PodcastPlayback.Finished - TimeSpan.FromSeconds(1),
            PodcastPlayback.ResumeFrom(length - PodcastPlayback.Finished - TimeSpan.FromSeconds(1), length));
    }

    [Fact]
    public void AnUnknownLengthKeepsTheResumePoint()
    {
        Assert.Equal(TimeSpan.FromMinutes(14), PodcastPlayback.ResumeFrom(TimeSpan.FromMinutes(14), TimeSpan.Zero));
    }

    [Fact]
    public void ABackwardsPointIsTheStart()
    {
        Assert.Equal(TimeSpan.Zero, PodcastPlayback.ResumeFrom(TimeSpan.FromSeconds(-3), TimeSpan.FromMinutes(52)));
    }

    [Fact]
    public void TheSettingsAreHeld()
    {
        var playback = new HeldPlayback();
        Assert.Null(playback.Settings);

        playback.Settings = Settings;

        Assert.Same(Settings, playback.Settings);
    }
}
