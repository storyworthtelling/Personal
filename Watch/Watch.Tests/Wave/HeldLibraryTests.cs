using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The library the wrist holds for Now playing (P14 C3): a track's or an episode's words, length and whether it plays only
/// through the phone, gathered a part at a time from Score's pages as Dash gathers the Rolodex, in memory only.
/// </summary>
public class HeldLibraryTests
{
    [Fact]
    public void ATrackIsItsWords()
    {
        var item = WaveItem.Of(Owned);

        Assert.Equal(new WaveItem(FieldNotes, WaveMedium.Music, "Field Notes", "The Juniper Trio", TimeSpan.FromSeconds(222), false), item);
    }

    [Fact]
    public void AStreamedTrackCarriesItsFlagAlone()
    {
        Assert.True(WaveItem.Of(Streamed).Phone);
        Assert.Equal("Robin Hale", WaveItem.Of(Streamed).Artist);
    }

    [Fact]
    public void ATrackWithNoArtistTakesItsAlbumArtist()
    {
        var item = WaveItem.Of(Owned with { Artist = "" });

        Assert.Equal("The Juniper Trio", item.Artist);
    }

    [Fact]
    public void ABlankTitleIsUntitled()
    {
        var item = WaveItem.Of(Owned with { Title = "  " });

        Assert.Equal(WaveWords.Untitled, item.Title);
    }

    [Fact]
    public void AnEpisodesArtistIsItsShow()
    {
        var item = WaveItem.Of(Episode);

        Assert.Equal(new WaveItem(Episode42, WaveMedium.Podcast, "Episode 42", "The Long Field", TimeSpan.FromMinutes(52), false), item);
    }

    [Fact]
    public void APartIsHeldWholeAndReplaced()
    {
        var library = new HeldLibrary();
        library.Hold(LibraryPart.Tracks, Edition, [WaveItem.Of(Owned), WaveItem.Of(Second)]);
        library.Hold(LibraryPart.Episodes, Edition, [WaveItem.Of(Episode)]);

        Assert.Equal("Low Tide", library.Item(LowTide)!.Title);
        Assert.Equal(3, library.Count);

        library.Hold(LibraryPart.Tracks, "e1111111111111111", [WaveItem.Of(Streamed)]);

        Assert.Null(library.Item(LowTide));
        Assert.NotNull(library.Item(HarborLights));
        Assert.NotNull(library.Item(Episode42));
        Assert.Equal("e1111111111111111", library.Edition(LibraryPart.Tracks));
        Assert.Equal(Edition, library.Edition(LibraryPart.Episodes));
        Assert.Equal(2, library.Count);
    }

    [Fact]
    public void NothingGatheredIsNothing()
    {
        var library = new HeldLibrary();

        Assert.Null(library.Item(FieldNotes));
        Assert.Null(library.Item(null));
        Assert.Null(library.Edition(LibraryPart.Tracks));
        Assert.Equal(0, library.Count);
    }

    [Fact]
    public void TheLibrarySaysNothingOfItsItems()
    {
        // Interpolated into a line by mistake, it writes no title and no id.
        var library = new HeldLibrary();
        library.Hold(LibraryPart.Tracks, Edition, [WaveItem.Of(Owned)]);

        Assert.DoesNotContain("Field Notes", library.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(FieldNotes, library.ToString(), StringComparison.Ordinal);
    }

    // ---- gathering ----

    [Fact]
    public async Task EveryPageIsGatheredInTurn()
    {
        var asked = new List<int>();
        var pages = new[] { new LibraryTracks(0, 2, Edition, [Owned, Second]), new LibraryTracks(1, 2, Edition, [Streamed]) };

        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks, ask =>
        {
            asked.Add(ask.Page);
            Assert.Equal(LibraryPart.Tracks, ask.Part);
            return Task.FromResult(new LibraryAnswer(pages[ask.Page], null));
        });

        Assert.Equal([0, 1], asked);
        Assert.Equal([FieldNotes, LowTide, HarborLights], fetch.Items!.Select(item => item.Id));
        Assert.Equal(Edition, fetch.Edition);
        Assert.Null(fetch.Trouble);
    }

    [Fact]
    public async Task EpisodesAreGatheredToo()
    {
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Episodes,
            _ => Task.FromResult(new LibraryAnswer(new LibraryEpisodes(0, 1, Edition, [Episode]), null)));

        Assert.Equal(WaveMedium.Podcast, Assert.Single(fetch.Items!).Medium);
    }

    [Fact]
    public async Task AnEmptyLibraryIsOnePage()
    {
        var count = 0;
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks, _ =>
        {
            count++;
            return Task.FromResult(new LibraryAnswer(new LibraryTracks(0, 1, Edition, []), null));
        });

        Assert.Equal(1, count);
        Assert.Empty(fetch.Items!);
    }

    [Fact]
    public async Task ALibraryThatChangedStartsAgain()
    {
        var asked = new List<int>();
        var round = 0;
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks, ask =>
        {
            asked.Add(ask.Page);
            var edition = ask.Page == 1 && round++ == 0 ? "e1111111111111111" : Edition;
            WaveTrack[] tracks = ask.Page == 0 ? [Owned] : [Second];
            return Task.FromResult(new LibraryAnswer(new LibraryTracks(ask.Page, 2, edition, tracks), null));
        });

        Assert.Equal([0, 1, 0, 1], asked);
        Assert.Equal([FieldNotes, LowTide], fetch.Items!.Select(item => item.Id));
    }

    [Fact]
    public async Task ALibraryThatKeepsChangingIsSaid()
    {
        var edition = 0;
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks, ask => Task.FromResult(
            new LibraryAnswer(new LibraryTracks(ask.Page, 2, $"e{(ask.Page == 0 ? 0 : ++edition):D16}", [Owned]), null)));

        Assert.Null(fetch.Items);
        Assert.Equal(WaveTrouble.Changing, fetch.Trouble);
    }

    [Fact]
    public async Task APageThatDidntComeIsSaid()
    {
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks, ask => Task.FromResult(ask.Page == 0
            ? new LibraryAnswer(new LibraryTracks(0, 2, Edition, [Owned]), null)
            : new LibraryAnswer(null, WaveTrouble.NoAnswer)));

        Assert.Null(fetch.Items);
        Assert.Equal(WaveTrouble.NoAnswer, fetch.Trouble);
    }

    [Fact]
    public async Task ThePartAnsweredMustBeThePartAsked()
    {
        // An episodes page where tracks were asked for is no answer.
        var fetch = await LibraryGathering.GatherAsync(LibraryPart.Tracks,
            _ => Task.FromResult(new LibraryAnswer(new LibraryEpisodes(0, 1, Edition, [Episode]), null)));

        Assert.Null(fetch.Items);
        Assert.Equal(WaveTrouble.Unreadable, fetch.Trouble);
    }

    [Fact]
    public async Task PlaylistsArentGatheredHere()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => LibraryGathering.GatherAsync(LibraryPart.Playlists,
            _ => Task.FromResult(new LibraryAnswer(null, WaveTrouble.NoAnswer))));
    }

    [Fact]
    public void TheRestartsAreTheRolodexs()
    {
        Assert.Equal(2, LibraryGathering.Restarts);
    }
}
