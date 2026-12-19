using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// Score's Music tab as the owner's approved boards draw it (Dec 2026): the ways in as clippings pasted on score
/// paper, an album with its cover taped big, an artist with their photo and their albums laid loosely below.
/// </summary>
public class MusicPagesTests
{
    private static Track Song(string id, string artist, string album, string genre = "Folk", int number = 1,
        int seconds = 200, string? art = null) =>
        new(id, "Song " + id, artist, album, artist, number, 1, genre, TimeSpan.FromSeconds(seconds), art);

    private static readonly MusicCatalog Library = new([
        Song("1", "Wren Abbott", "Lighthouse Hours", art: "/c/lighthouse.jpg", number: 1),
        Song("2", "Wren Abbott", "Lighthouse Hours", art: "/c/lighthouse.jpg", number: 2),
        Song("3", "Wren Abbott", "Long Road West", art: "/c/road.jpg"),
        Song("4", "Juniper Vale", "City at First Light", genre: "Jazz", art: "/c/city.jpg"),
        Song("5", "Juniper Vale", "City at First Light", genre: "Jazz", art: "/c/city.jpg", number: 2),
        Song("6", "Robin Hale", "Rain on Fenwick Street", genre: "Jazz", art: "/c/rain.jpg"),
    ]);

    // ---- The ways in ----

    [Fact]
    public void TheWaysInAreTheOwnersFiveInTheOwnersOrder()
    {
        var ways = MusicMenu.Ways(Library, [], _ => null);

        Assert.Equal(
            [MusicWay.Artists, MusicWay.Genres, MusicWay.Albums, MusicWay.Songs, MusicWay.Playlists],
            ways.Select(way => way.Way));
    }

    [Fact]
    public void EachWayInCountsWhatItLeadsTo()
    {
        var ways = MusicMenu.Ways(Library, [[], []], _ => null).ToDictionary(way => way.Way);

        Assert.Equal(3, ways[MusicWay.Artists].Count);
        Assert.Equal(2, ways[MusicWay.Genres].Count);
        Assert.Equal(4, ways[MusicWay.Albums].Count);
        Assert.Equal(6, ways[MusicWay.Songs].Count);
        Assert.Equal(2, ways[MusicWay.Playlists].Count);
    }

    [Fact]
    public void NoTwoClippingsShowTheSamePictureWhileTheLibraryHasEnough()
    {
        var fifth = Song("7", "Sam Reed", "Harbour Songs", art: "/c/harbour.jpg");
        var library = new MusicCatalog([.. Library.Songs(), fifth]);

        var ways = MusicMenu.Ways(library, [[fifth, Library.Songs()[0]]], _ => null);

        var pictures = ways.Select(way => way.ArtRef).ToList();
        Assert.All(pictures, Assert.NotNull);
        Assert.Equal(5, pictures.Distinct().Count());
    }

    [Fact]
    public void ALibraryOfFewerCoversRepeatsOneRatherThanLeaveAClippingBlank()
    {
        var ways = MusicMenu.Ways(Library, [[Library.Songs()[0]]], _ => null);

        Assert.All(ways, way => Assert.NotNull(way.ArtRef));
        Assert.Equal(4, ways.Select(way => way.ArtRef).Distinct().Count());
    }

    [Fact]
    public void ArtistsWearTheBiggestArtistsOwnPhotoWhenThereIsOne()
    {
        var ways = MusicMenu.Ways(Library, [], artist => artist == "Wren Abbott" ? "/p/wren.jpg" : null);

        Assert.Equal("/p/wren.jpg", ways.Single(way => way.Way == MusicWay.Artists).ArtRef);
    }

    [Fact]
    public void AnEmptyLibraryStillOffersEveryWayInWithNoPicture()
    {
        var ways = MusicMenu.Ways(new MusicCatalog([]), [], _ => null);

        Assert.Equal(5, ways.Count);
        Assert.All(ways, way => Assert.Null(way.ArtRef));
        Assert.All(ways, way => Assert.Equal(0, way.Count));
    }

    [Fact]
    public void TheClippingsLieWhereTheBoardLaidThemAndFitThePage()
    {
        const float Width = 300;
        var places = Enum.GetValues<MusicWay>().Select(way => MusicMenu.Place(way, Width)).ToList();

        Assert.All(places, place =>
        {
            Assert.InRange(place.LeftDp, 0, Width);
            Assert.InRange(place.LeftDp + place.WidthDp, 0, Width);
            Assert.InRange(place.TopDp + place.HeightDp, 0, MusicMenu.HeightDp(Width));
            Assert.InRange(Math.Abs(place.Tilt), 0.8f, 2.5f);
        });

        // Two clippings to a row, then Playlists alone and wide along the foot.
        var playlists = MusicMenu.Place(MusicWay.Playlists, Width);
        Assert.True(playlists.WidthDp > MusicMenu.Place(MusicWay.Artists, Width).WidthDp);
        Assert.True(playlists.TopDp > MusicMenu.Place(MusicWay.Songs, Width).TopDp);
    }

    [Fact]
    public void AWiderPageScalesTheClippingsUp()
    {
        Assert.Equal(
            MusicMenu.Place(MusicWay.Albums, 300).WidthDp * 2,
            MusicMenu.Place(MusicWay.Albums, 600).WidthDp, 3);
    }

    // ---- An album ----

    [Fact]
    public void AnAlbumsLineSaysWhoHowManyAndHowLong()
    {
        var album = Library.Albums().Single(a => a.Name == "Lighthouse Hours");

        Assert.Equal("Wren Abbott · 2 songs · 7 min", AlbumWords.Line(album));
    }

    [Fact]
    public void AnAlbumOfOneSongSaysSong()
    {
        var album = Library.Albums().Single(a => a.Name == "Long Road West");

        Assert.Equal("Wren Abbott · 1 song · 3 min", AlbumWords.Line(album));
    }

    [Fact]
    public void ASongIsNumberedByItsTagElseByItsPlace()
    {
        Assert.Equal("4", AlbumWords.Number(Song("x", "A", "B", number: 4), 0));
        Assert.Equal("3", AlbumWords.Number(Song("x", "A", "B", number: 0), 2));
    }

    [Fact]
    public void ASongsLengthIsTheClockAndNothingWhenUnknown()
    {
        Assert.Equal("3:48", AlbumWords.Length(Song("x", "A", "B", seconds: 228)));
        Assert.Equal(string.Empty, AlbumWords.Length(Song("x", "A", "B", seconds: 0)));
    }

    // ---- An artist ----

    [Fact]
    public void AnArtistsLineCountsAlbumsAndSongs()
    {
        Assert.Equal("2 albums · 3 songs",
            ArtistWords.Line(Library.AlbumsByArtist("Wren Abbott"), Library.TracksByArtist("Wren Abbott")));
        Assert.Equal("1 album · 1 song",
            ArtistWords.Line(Library.AlbumsByArtist("Robin Hale"), Library.TracksByArtist("Robin Hale")));
    }

    [Fact]
    public void ThePhotoLineSaysWhoseItIsAndHowToChangeIt()
    {
        Assert.Equal("Your own photo", ArtistWords.PhotoSource(ArtistPhotoSource.Own, looking: false));
        Assert.Equal("Change the photo", ArtistWords.PhotoAction(ArtistPhotoSource.Own));
        Assert.Equal("No photo of them yet", ArtistWords.PhotoSource(null, looking: false));
        Assert.Equal("Use my own photo", ArtistWords.PhotoAction(null));
        Assert.Equal("Use my own photo", ArtistWords.PhotoAction(ArtistPhotoSource.ArtistSite));
    }

    [Fact]
    public void AnArtistsAlbumsLieTwoToARowUnderThePhotoNeverSquare()
    {
        const float Width = 300;
        var places = Enumerable.Range(0, 5).Select(i => ArtistShelf.Place(i, Width)).ToList();

        Assert.True(places[1].LeftDp > places[0].LeftDp + places[0].WidthDp / 2); // the second sits beside the first
        Assert.True(places[2].TopDp > places[0].TopDp + places[0].HeightDp);   // the third starts a new row
        Assert.All(places, place =>
        {
            Assert.InRange(place.LeftDp + place.WidthDp, 0, Width);
            Assert.InRange(place.TopDp + place.HeightDp, 0, ArtistShelf.HeightDp(5, Width));
            Assert.InRange(Math.Abs(place.Tilt), 0.8f, 2.5f);
        });
        Assert.NotEqual(Math.Sign(places[0].Tilt), Math.Sign(places[1].Tilt)); // neighbours lean apart
    }

    [Fact]
    public void AnArtistsOwnPhotoIsKeptUnderANameThatSaysNothingOfThem()
    {
        var name = ArtistPhotos.FileName("Wren Abbott");

        Assert.Equal(name, ArtistPhotos.FileName("wren abbott")); // the catalog groups names without case
        Assert.NotEqual(name, ArtistPhotos.FileName("Juniper Vale"));
        Assert.DoesNotContain("Wren", name, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".jpg", name, StringComparison.Ordinal);
    }

    // ---- The tops of the pages ----

    [Fact]
    public void AnAlbumsCoverLiesBigAtTheRightAndItsArtistSmallerAtTheLeftBothOnThePage()
    {
        const float Width = 300;
        var cover = AlbumHead.Cover(Width);
        var artist = AlbumHead.Artist(Width);

        Assert.True(cover.WidthDp > artist.WidthDp);
        Assert.True(cover.LeftDp > artist.LeftDp);
        Assert.True(cover.LeftDp + cover.WidthDp <= Width);
        Assert.True(Math.Max(cover.TopDp + cover.HeightDp, artist.TopDp + artist.HeightDp) <= AlbumHead.HeightDp(Width));
        Assert.All([cover, artist], place => Assert.InRange(Math.Abs(place.Tilt), 0.8f, 2.5f));
    }

    [Fact]
    public void AnArtistsPhotoHasItsWordsBesideItAndTheirAlbumsBelow()
    {
        const float Width = 300;
        var photo = ArtistHead.Photo(Width);
        var words = ArtistHead.Words(Width);

        Assert.True(words.LeftDp >= photo.LeftDp + photo.WidthDp);
        Assert.True(words.LeftDp + words.WidthDp <= Width);
        Assert.True(ArtistHead.ShelfTopDp(Width) >= photo.TopDp + photo.HeightDp);
    }
}
