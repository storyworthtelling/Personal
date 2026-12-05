using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveBrowseTests;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Up next (P14 C4; mock: Podcasts): what the queue plays after the item playing, a song as its title and artist, an episode
/// as its show over its title and the time left, from its resume point.
/// </summary>
public class UpNextTests
{
    private static HeldLibrary Library()
    {
        var library = new HeldLibrary();
        library.Hold(new GatheredPart(LibraryPart.Tracks, Edition, Shelves with { Playlists = [], Episodes = [] }));
        library.Hold(new GatheredPart(LibraryPart.Episodes, Edition, LibraryShelves.Empty with { Episodes = [Episode, BreadAgain] }));
        return library;
    }

    [Fact]
    public void MusicAfterWhatPlays()
    {
        var rows = UpNext.Rows(MusicQueue, Library(), FieldNotes);

        Assert.Equal([new UpNextRow(LowTide, "Low Tide", "The Juniper Trio"), new UpNextRow(HarborLights, "Harbor Lights", "Robin Hale")], rows);
    }

    [Fact]
    public void NothingPlayingIsTheWholeQueue()
    {
        Assert.Equal([FieldNotes, LowTide, HarborLights], UpNext.Rows(MusicQueue, Library(), null).Select(row => row.Id));
        Assert.Equal([FieldNotes, LowTide, HarborLights], UpNext.Rows(MusicQueue, Library(), Bread).Select(row => row.Id));
    }

    [Fact]
    public void AnEpisodeIsItsShowAndTimeLeft()
    {
        var rows = UpNext.Rows(PodcastQueue, Library(), null);

        Assert.Equal(
            [new UpNextRow(Episode42, "The Long Field", "Episode 42 · 38 min left"), new UpNextRow(Bread, "Kitchen Science", "Bread, again · 51 min")],
            rows);
    }

    [Fact]
    public void AnItemNotGatheredIsUntitled()
    {
        var rows = UpNext.Rows(MusicQueue with { Items = [new QueueEntry("t9999999999999999", TimeSpan.Zero, DateTimeOffset.UnixEpoch)] }, Library(), null);

        Assert.Equal([new UpNextRow("t9999999999999999", WaveWords.Untitled, "")], rows);
    }

    [Fact]
    public void TheLastPlayingIsNothingUpNext()
    {
        Assert.Empty(UpNext.Rows(MusicQueue, Library(), HarborLights));
    }

    [Fact]
    public void AnUpNextItemHasItsChoices()
    {
        Assert.Equal([ItemChoice.Play, ItemChoice.Remove], UpNext.Choices);
    }
}
