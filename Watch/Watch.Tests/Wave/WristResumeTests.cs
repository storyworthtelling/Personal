using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The release C fix round, findings 2 and 9: where an item the player moves on to starts (its point in the shared queue),
/// the point kept for the item being left (its last tick's), no point told in an item's first seconds (one would overwrite a
/// real later point with about nothing), and a point every few minutes while an episode plays.
/// </summary>
public class WristResumeTests
{
    private static readonly TimeSpan EpisodeLength = TimeSpan.FromMinutes(52);

    [Fact]
    public void TheNextItemStartsAtItsPoint()
    {
        Assert.Equal(TimeSpan.FromMinutes(14), WristResume.StartAt(PodcastQueue, Episode42, EpisodeLength));
    }

    [Fact]
    public void AFinishedItemStartsAgain()
    {
        var queue = QueueMerge.Resumed(PodcastQueue, Episode42, EpisodeLength - TimeSpan.FromSeconds(5), T0);

        Assert.Equal(TimeSpan.Zero, WristResume.StartAt(queue, Episode42, EpisodeLength));
    }

    [Fact]
    public void AnItemNotQueuedStartsAtTheStart()
    {
        Assert.Equal(TimeSpan.Zero, WristResume.StartAt(PodcastQueue, Bread, EpisodeLength));
        Assert.Equal(TimeSpan.Zero, WristResume.StartAt(PodcastQueue, FieldNotes, TimeSpan.FromMinutes(4)));
    }

    [Fact]
    public void TheFirstSecondsAreNoPoint()
    {
        Assert.False(WristResume.Worth(TimeSpan.Zero));
        Assert.False(WristResume.Worth(WristResume.FirstSeconds - TimeSpan.FromMilliseconds(1)));
        Assert.True(WristResume.Worth(WristResume.FirstSeconds));
    }

    [Fact]
    public void TheItemLeftKeepsItsLastTick()
    {
        var tick = new ResumeTick(Episode42, TimeSpan.FromMinutes(31));

        Assert.Equal(tick, WristResume.Leaving(tick, Bread));
    }

    [Fact]
    public void ATickOfTheItemArrivedIsNotTheOneLeft()
    {
        Assert.Null(WristResume.Leaving(new ResumeTick(Bread, TimeSpan.FromMinutes(2)), Bread));
    }

    [Fact]
    public void AnItemLeftInItsFirstSecondsKeepsNothing()
    {
        Assert.Null(WristResume.Leaving(new ResumeTick(Episode42, TimeSpan.FromSeconds(3)), Bread));
        Assert.Null(WristResume.Leaving(null, Bread));
    }

    [Fact]
    public void AnEpisodeTellsItsPointEveryFewMinutes()
    {
        var at = TimeSpan.FromMinutes(20);

        Assert.True(WristResume.Due(WaveMedium.Podcast, at, null, T0));
        Assert.False(WristResume.Due(WaveMedium.Podcast, at, T0, T0 + WristResume.EpisodeEvery - TimeSpan.FromSeconds(1)));
        Assert.True(WristResume.Due(WaveMedium.Podcast, at, T0, T0 + WristResume.EpisodeEvery));
    }

    [Fact]
    public void MusicAndAnEpisodesFirstSecondsTellNothing()
    {
        Assert.False(WristResume.Due(WaveMedium.Music, TimeSpan.FromMinutes(3), null, T0));
        Assert.False(WristResume.Due(WaveMedium.Podcast, TimeSpan.FromSeconds(4), null, T0));
    }

    [Fact]
    public void EveryFewMinutesIsMinutes()
    {
        Assert.InRange(WristResume.EpisodeEvery, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5));
        Assert.InRange(WristResume.FirstSeconds, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(30));
    }
}
