using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Browse on the wrist (P14 C4, W-6.1.6, A19; mock: Browse): artists, albums, playlists, genres, songs and the podcasts,
/// read from the library the wrist holds, each list in an order a person scans, each song opening its own few choices.
/// </summary>
public class WaveBrowseTests
{
    internal const string Untagged = "t3333333333333333";

    internal static readonly WaveTrack Bare = new(Untagged, "Demo", "", "", "", "", 0, 0, TimeSpan.FromSeconds(60), 0, Phone: false);

    internal static readonly WaveEpisode BreadAgain =
        new(Bread, KitchenScience, "Kitchen Science", "Bread, again", T0.AddDays(-1), TimeSpan.FromMinutes(51), Played: true);

    internal static readonly WavePlaylist RoadTripList = new(RoadTrip, "Road trip", [LowTide, "t9999999999999999", FieldNotes]);

    // Out of the album's own order on purpose: Low Tide (2) before Field Notes (1).
    internal static readonly LibraryShelves Shelves = new([Second, Streamed, Owned, Bare], [RoadTripList], [Episode, BreadAgain]);

    [Fact]
    public void HomeIsTheMockupsList()
    {
        var home = WaveBrowse.Home();

        Assert.Equal(
            ["Search by voice", "Playlists", "Artists", "Albums", "Genres", "Songs", "Up next", "Podcasts", "Match your steps"],
            home.Rows.Select(row => row.Label));
        Assert.Equal(new BrowseTarget(BrowseKind.Tempo), home.Rows[8].Target);
        Assert.Equal(BrowseKind.Search, home.Rows[0].Target.Kind);
        Assert.Equal(new BrowseTarget(BrowseKind.UpNext, nameof(WaveMedium.Music)), home.Rows[6].Target);
        Assert.Equal(new BrowseTarget(BrowseKind.UpNext, nameof(WaveMedium.Podcast)), home.Rows[7].Target);
    }

    [Fact]
    public void ArtistsAreSortedOnce()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Artists));

        Assert.Equal(["The Juniper Trio", "Robin Hale", "Unknown artist"], page.Rows.Select(row => row.Label));
        Assert.Equal(["2 songs", "1 song", "1 song"], page.Rows.Select(row => row.Detail));
        Assert.Equal(new BrowseTarget(BrowseKind.Artist, "The Juniper Trio"), page.Rows[0].Target);
    }

    [Fact]
    public void AnArtistsSongsAreInAlbumOrder()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Artist, "The Juniper Trio"));

        Assert.Equal("The Juniper Trio", page.Heading);
        Assert.Equal(["Field Notes", "Low Tide"], page.Rows.Select(row => row.Label));
        Assert.Equal([FieldNotes, LowTide], page.Items);
        Assert.Equal(WaveMedium.Music, page.Medium);
        Assert.Equal(new BrowseTarget(BrowseKind.Track, FieldNotes), page.Rows[0].Target);
    }

    [Fact]
    public void AlbumsNameTheirArtist()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Albums));

        Assert.Equal(["Coastline", "Low Country", "Unknown album"], page.Rows.Select(row => row.Label));
        Assert.Equal(["Robin Hale", "The Juniper Trio", "Unknown artist"], page.Rows.Select(row => row.Detail));
    }

    [Fact]
    public void AnAlbumIsInTrackOrder()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Album, "Low Country", "The Juniper Trio"));

        Assert.Equal("Low Country", page.Heading);
        Assert.Equal([FieldNotes, LowTide], page.Items);
    }

    [Fact]
    public void GenresAndTheirSongs()
    {
        var genres = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Genres));
        var folk = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Genre, "Folk"));

        Assert.Equal(["Folk", "Indie", "Unknown genre"], genres.Rows.Select(row => row.Label));
        Assert.Equal([FieldNotes, LowTide], folk.Items);
    }

    [Fact]
    public void SongsAreByTitle()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Songs));

        Assert.Equal(["Demo", "Field Notes", "Harbor Lights", "Low Tide"], page.Rows.Select(row => row.Label));
        Assert.Equal(["Unknown artist", "The Juniper Trio", "Robin Hale", "The Juniper Trio"], page.Rows.Select(row => row.Detail));
    }

    [Fact]
    public void AStreamedSongLooksTheSame()
    {
        // A73: nothing on a row says where a song lives.
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Songs));
        var harbor = page.Rows.Single(row => row.Target.Key == HarborLights);

        Assert.Equal(new BrowseRow("Harbor Lights", "Robin Hale", new BrowseTarget(BrowseKind.Track, HarborLights)), harbor);
    }

    [Fact]
    public void APlaylistKeepsItsOrder()
    {
        var playlists = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Playlists));
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Playlist, RoadTrip));

        Assert.Equal([new BrowseRow("Road trip", "2 songs", new BrowseTarget(BrowseKind.Playlist, RoadTrip))], playlists.Rows);
        Assert.Equal("Road trip", page.Heading);
        Assert.Equal([LowTide, FieldNotes], page.Items);
    }

    [Fact]
    public void ShowsAreNewestFirst()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Shows));

        Assert.Equal(["Kitchen Science", "The Long Field"], page.Rows.Select(row => row.Label));
        Assert.Equal(new BrowseTarget(BrowseKind.Show, KitchenScience), page.Rows[0].Target);
    }

    [Fact]
    public void AShowsEpisodesSayTheirLength()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Show, LongField));

        Assert.Equal("The Long Field", page.Heading);
        Assert.Equal(WaveMedium.Podcast, page.Medium);
        Assert.Equal([new BrowseRow("Episode 42", "52 min", new BrowseTarget(BrowseKind.Episode, Episode42))], page.Rows);
    }

    [Fact]
    public void AHeardEpisodeSaysSo()
    {
        var page = WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Show, KitchenScience));

        Assert.Equal("Heard", page.Rows.Single().Detail);
    }

    [Fact]
    public void AnEmptyShelfSaysSo()
    {
        var page = WaveBrowse.Open(LibraryShelves.Empty, new BrowseTarget(BrowseKind.Songs));

        Assert.Empty(page.Rows);
        Assert.Equal(WaveWords.LibraryEmpty, page.Empty);
    }

    [Fact]
    public void AListWithRowsSaysNothing()
    {
        Assert.Null(WaveBrowse.Open(Shelves, new BrowseTarget(BrowseKind.Songs)).Empty);
    }

    [Fact]
    public void ASongHasItsChoices()
    {
        var item = WaveBrowse.Item(Shelves, FieldNotes)!;

        Assert.Equal("Field Notes", item.Title);
        Assert.Equal("The Juniper Trio", item.Artist);
        Assert.Equal(WaveMedium.Music, item.Medium);
        Assert.Equal([ItemChoice.Play, ItemChoice.PlayNext, ItemChoice.AddToEnd], item.Choices);
    }

    [Fact]
    public void AnEpisodeNamesItsShow()
    {
        var item = WaveBrowse.Item(Shelves, Episode42)!;

        Assert.Equal("The Long Field", item.Artist);
        Assert.Equal(WaveMedium.Podcast, item.Medium);
    }

    [Fact]
    public void AnUnknownItemIsNone()
    {
        Assert.Null(WaveBrowse.Item(Shelves, "t9999999999999999"));
    }

    [Fact]
    public void EveryChoiceHasItsWords()
    {
        Assert.Equal(["Play", "Play next", "Add to the end", "Remove"], Enum.GetValues<ItemChoice>().Select(WaveWords.For));
    }
}
