using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveBrowseTests;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Search by voice (P14 C4, W-6.1.6, A19): the words the system's dictation heard, matched on the wrist against the library
/// it holds (no matching service): every word said begins a word of a name, whatever the case, accents or punctuation, and
/// the finds come artists first, then albums, playlists, songs, shows and episodes.
/// </summary>
public class WaveSearchTests
{
    [Fact]
    public void NothingSaidFindsNothing()
    {
        Assert.Empty(WaveSearch.Find(Shelves, "  ,. "));
        Assert.Empty(WaveSearch.Find(Shelves, null));
    }

    [Fact]
    public void AWordBeginsAName()
    {
        var found = WaveSearch.Find(Shelves, "low");

        Assert.Equal(
            [new BrowseTarget(BrowseKind.Album, "Low Country", "The Juniper Trio"), new BrowseTarget(BrowseKind.Track, LowTide)],
            found.Select(row => row.Target));
    }

    [Fact]
    public void AnArtistComesFirst()
    {
        var found = WaveSearch.Find(Shelves, "juniper");

        Assert.Equal(
            [BrowseKind.Artist, BrowseKind.Album, BrowseKind.Track, BrowseKind.Track],
            found.Select(row => row.Target.Kind));
        Assert.Equal("The Juniper Trio", found[0].Label);
    }

    [Fact]
    public void EveryWordMustBeginOne()
    {
        var found = WaveSearch.Find(Shelves, "low juniper");

        Assert.Equal([new BrowseTarget(BrowseKind.Album, "Low Country", "The Juniper Trio"), new BrowseTarget(BrowseKind.Track, LowTide)],
            found.Select(row => row.Target));
    }

    [Fact]
    public void DictationsCaseAndPunctuationDontMatter()
    {
        var found = WaveSearch.Find(Shelves, "HARBOR lights.");

        Assert.Equal([new BrowseTarget(BrowseKind.Track, HarborLights)], found.Select(row => row.Target));
    }

    [Fact]
    public void APlaylistIsFound()
    {
        var found = WaveSearch.Find(Shelves, "road");

        Assert.Equal([new BrowseRow("Road trip", "2 songs", new BrowseTarget(BrowseKind.Playlist, RoadTrip))], found);
    }

    [Fact]
    public void ShowsAndEpisodesAreFound()
    {
        var found = WaveSearch.Find(Shelves, "kitchen");

        Assert.Equal(
            [new BrowseTarget(BrowseKind.Show, KitchenScience), new BrowseTarget(BrowseKind.Episode, Bread)],
            found.Select(row => row.Target));
    }

    [Fact]
    public void NothingByThatNameIsEmpty()
    {
        Assert.Empty(WaveSearch.Find(Shelves, "juniper berries"));
    }

    [Fact]
    public void TheFindsAreCapped()
    {
        var many = Enumerable.Range(0, 100)
            .Select(index => Owned with { Id = $"t{index:x16}", Title = $"Field Notes {index}" })
            .ToList();

        var found = WaveSearch.Find(new LibraryShelves(many, [], []), "field");

        Assert.Equal(WaveSearch.Most, found.Count);
    }
}
