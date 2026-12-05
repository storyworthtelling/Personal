using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The whole library on the wrist for browse (P14 C4, W-6.1.6): every part, playlists included, gathered a page at a time as
/// Now playing's words are, and held whole beside them in memory, so browse and search read what the phone sent.
/// </summary>
public class LibraryShelvesTests
{
    private static readonly WavePlaylist RoadTripList = new(RoadTrip, "Road trip", [LowTide, FieldNotes]);

    [Fact]
    public async Task PlaylistsAreGatheredWhole()
    {
        var fetch = await LibraryGathering.GatherPartAsync(LibraryPart.Playlists, ask => Task.FromResult(
            new LibraryAnswer(new LibraryPlaylists(ask.Page, 1, Edition, [RoadTripList]), null)));

        Assert.Null(fetch.Trouble);
        Assert.Equal(LibraryPart.Playlists, fetch.Gathered!.Part);
        Assert.Equal(Edition, fetch.Gathered.Edition);
        Assert.Equal([RoadTripList], fetch.Gathered.Shelves.Playlists);
        Assert.Empty(fetch.Gathered.Shelves.Tracks);
    }

    [Fact]
    public async Task TracksAreGatheredAsTheyCame()
    {
        var fetch = await LibraryGathering.GatherPartAsync(LibraryPart.Tracks, ask => Task.FromResult(
            new LibraryAnswer(new LibraryTracks(ask.Page, 2, Edition, ask.Page == 0 ? [Owned] : [Second, Streamed]), null)));

        Assert.Equal([Owned, Second, Streamed], fetch.Gathered!.Shelves.Tracks);
    }

    [Fact]
    public async Task ATroubleIsSaid()
    {
        var fetch = await LibraryGathering.GatherPartAsync(LibraryPart.Episodes, _ => Task.FromResult(new LibraryAnswer(null, WaveTrouble.NoPhone)));

        Assert.Null(fetch.Gathered);
        Assert.Equal(WaveTrouble.NoPhone, fetch.Trouble);
    }

    [Fact]
    public async Task AnotherPartsPageIsNoAnswer()
    {
        var fetch = await LibraryGathering.GatherPartAsync(LibraryPart.Playlists, ask => Task.FromResult(
            new LibraryAnswer(new LibraryTracks(ask.Page, 1, Edition, [Owned]), null)));

        Assert.Equal(WaveTrouble.Unreadable, fetch.Trouble);
    }

    [Fact]
    public void HeldWholeBesideTheWords()
    {
        var library = new HeldLibrary();
        library.Hold(new GatheredPart(LibraryPart.Tracks, Edition, LibraryShelves.Empty with { Tracks = [Owned, Streamed] }));
        library.Hold(new GatheredPart(LibraryPart.Playlists, "e1111111111111111", LibraryShelves.Empty with { Playlists = [RoadTripList] }));
        library.Hold(new GatheredPart(LibraryPart.Episodes, Edition, LibraryShelves.Empty with { Episodes = [Episode] }));

        var shelves = library.Shelves;
        Assert.Equal([Owned, Streamed], shelves.Tracks);
        Assert.Equal([RoadTripList], shelves.Playlists);
        Assert.Equal([Episode], shelves.Episodes);
        Assert.Equal("Field Notes", library.Item(FieldNotes)!.Title);
        Assert.Equal("e1111111111111111", library.Edition(LibraryPart.Playlists));
        Assert.Equal(Owned, library.Track(FieldNotes));
        Assert.Equal(Episode, library.Episode(Episode42));
        Assert.Null(library.Episode(FieldNotes));
    }

    [Fact]
    public void APartHeldAgainReplacesItsShelf()
    {
        var library = new HeldLibrary();
        library.Hold(new GatheredPart(LibraryPart.Tracks, Edition, LibraryShelves.Empty with { Tracks = [Owned, Streamed] }));
        library.Hold(new GatheredPart(LibraryPart.Tracks, "e1111111111111111", LibraryShelves.Empty with { Tracks = [Second] }));

        Assert.Equal([Second], library.Shelves.Tracks);
        Assert.Null(library.Item(FieldNotes));
    }

    [Fact]
    public void NothingHeldIsEmpty()
    {
        var shelves = new HeldLibrary().Shelves;

        Assert.Empty(shelves.Tracks);
        Assert.Empty(shelves.Playlists);
        Assert.Empty(shelves.Episodes);
    }
}
