using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// The Score card's approved boards 3, 5 and 6 (Dec 2026): a song's long press, Play next from search, and a playlist
/// you can see before it plays. Invented songs and people.
/// </summary>
public class ListeningPagesTests
{
    private static Track Song(string id, string title, string artist, string album, int seconds = 200,
        string? art = null, int number = 1) =>
        new(id, title, artist, album, artist, number, 1, "Folk", TimeSpan.FromSeconds(seconds), art);

    private static readonly Track[] All =
    [
        Song("1", "Harbour Light", "Wren Abbott", "Lighthouse Hours", 245, "/c/1.jpg", 1),
        Song("2", "North Platform", "Wren Abbott", "Lighthouse Hours", 238, "/c/1.jpg", 2),
        Song("3", "Harbour Street", "Ada Morrow", "Small Rain", 192, "/c/3.jpg"),
        Song("4", "Harbour Lights (live)", "The Fennels", "Ridge", 340, "/c/4.jpg"),
        Song("5", "Leaving the Harbour", "Jonah Ware", "Kitchen Light", 287, "/c/5.jpg"),
        Song("6", "Cedar Hall", "Ada Morrow", "Small Rain", 321, "/c/3.jpg", 2),
    ];

    private static readonly MusicCatalog Library = new(All);

    // ---- Board 3: every song's long press ----

    [Fact]
    public void ASongsCardOffersTheSameFourInTheBoardsOrder()
    {
        var card = SongCard.For(All[0]);

        Assert.Equal([SongAct.PlayNext, SongAct.AddToEnd, SongAct.Radio, SongAct.GoToArtist], card.Select(line => line.Act));
        Assert.Equal(
            ["Play next", "Add to the end of the queue", "Start a radio from this song", "Go to Wren Abbott"],
            card.Select(line => line.Words));
    }

    [Fact]
    public void TheRadioLeadsTheCard() =>
        Assert.Equal(SongAct.Radio, Assert.Single(SongCard.For(All[0]), line => line.Lead).Act);

    // ---- Board 5: search ----

    [Fact]
    public void SearchFindsSongsAlbumsAndArtistsByAnyOfTheirWords()
    {
        var found = LibrarySearch.Find(Library, "harbour");

        Assert.Equal(["Harbour Light", "Harbour Lights (live)", "Harbour Street", "Leaving the Harbour"],
            found.Songs.Select(track => track.DisplayTitle));
        Assert.Empty(found.Albums);
        Assert.Empty(found.Artists);
    }

    [Fact]
    public void SearchMatchesAnAlbumByItsNameOrItsArtist()
    {
        var found = LibrarySearch.Find(Library, "wren");

        Assert.Equal(["Lighthouse Hours"], found.Albums.Select(album => album.Name));
        Assert.Equal(["Wren Abbott"], found.Artists.Select(artist => artist.Name));
        Assert.Equal(2, found.Songs.Count);
    }

    [Fact]
    public void SearchIgnoresCaseAndAccents()
    {
        var library = new MusicCatalog([Song("9", "Café Song", "Ana Bó", "Rúa")]);

        Assert.Single(LibrarySearch.Find(library, "cafe").Songs);
        Assert.Single(LibrarySearch.Find(library, "BO").Artists);
    }

    [Fact]
    public void AnEmptySearchFindsNothing()
    {
        var found = LibrarySearch.Find(Library, "   ");

        Assert.True(found.IsEmpty);
    }

    [Fact]
    public void ALongSearchIsCutToAScreenOrTwo()
    {
        var many = new MusicCatalog(Enumerable.Range(0, 80).Select(i => Song($"{i}", $"Rain {i}", "Ada Morrow", "Small Rain")));

        Assert.Equal(LibrarySearch.MostSongs, LibrarySearch.Find(many, "rain").Songs.Count);
    }

    [Fact]
    public void AResultSaysWhoAndHowLong()
    {
        Assert.Equal("Wren Abbott · 4:05", SearchWords.Song(All[0]));
        Assert.Equal("Wren Abbott · 2 songs", SearchWords.Album(Library.Albums().First(album => album.Name == "Lighthouse Hours")));
    }

    [Fact]
    public void TheChipSaysInTheQueueOnceEverySongOfItIsQueued()
    {
        var album = Library.TracksInAlbum("Wren Abbott", "Lighthouse Hours");

        Assert.Equal("Play next", QueueChip.Words(album, ["1"]));
        Assert.Equal("In the queue", QueueChip.Words(album, ["2", "1", "9"]));
        Assert.False(QueueChip.Queued([], ["1"]));
    }

    [Fact]
    public void TheDogEarSaysWhatPlaysNext()
    {
        Assert.Equal("Harbour Light plays next.", QueueChip.Notice("Harbour Light"));
    }

    // ---- Board 6: a playlist before it plays ----

    [Fact]
    public void APlaylistsLineCountsItsSongsAndTimeAndSaysHowItWasMade()
    {
        var songs = Library.Songs();
        var rules = Playlist.FromRules("r", "Sunday Morning", PlaylistRules.Empty);
        var manual = Playlist.Manual("m", "Kitchen", ["1", "3"]);
        var shared = Playlist.Manual("s", "From Lee", ["1"]) with { From = "Lee" };

        Assert.Equal("6 songs · 27 min · made from rules", PlaylistPage.Line(rules, songs));
        Assert.Equal("2 songs · 7 min", PlaylistPage.Line(manual, manual.Tracks(songs)));
        Assert.Equal("1 song · 4 min · from Lee", PlaylistPage.Line(shared, shared.Tracks(songs)));
    }

    [Fact]
    public void ThreeDifferentCoversAreTapedAcrossTheTop()
    {
        var tracks = All;

        Assert.Equal(["/c/1.jpg", "/c/3.jpg", "/c/4.jpg"], PlaylistPage.Covers(tracks));
        Assert.Equal(["/c/3.jpg"], PlaylistPage.Covers([tracks[2], tracks[5]]));
        Assert.Empty(PlaylistPage.Covers([Song("x", "No Art", "Nobody", "None")]));
    }

    [Fact]
    public void TheCoversLieWhereTheBoardLaidThemAndScaleWithTheScreen()
    {
        var first = PlaylistPage.Cover(0, 310);
        var wide = PlaylistPage.Cover(2, 620);

        Assert.Equal(22, first.LeftDp);
        Assert.Equal(-5, first.Tilt);
        Assert.Equal(2 * (22 + 142), wide.LeftDp);
        Assert.Equal(300, PlaylistPage.HeightDp(620));
    }

    [Fact]
    public void EachSongIsNumberedInThePlaylistsOrderWithWhoAndHowLong()
    {
        var row = PlaylistPage.Row(All[3], 3);

        Assert.Equal("4", row.Number);
        Assert.Equal("Harbour Lights (live)", row.Title);
        Assert.Equal("The Fennels", row.Who);
        Assert.Equal("5:40", row.Length);
    }
}
