using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Gathering the library again when Score's edition moves (P14 C4, W-6.1.6): the wrist asks the first page of a part now and
/// then, and only a new edition is gathered whole; what it held stays until the new part is whole.
/// </summary>
public class LibraryRefreshTests
{
    private const string Newer = "e1111111111111111";

    [Fact]
    public void FirstTimeIsDue()
    {
        Assert.True(LibraryRefresh.Due(null, T0));
    }

    [Fact]
    public void DueEveryFewMinutes()
    {
        Assert.False(LibraryRefresh.Due(T0, T0 + LibraryRefresh.Every - TimeSpan.FromSeconds(1)));
        Assert.True(LibraryRefresh.Due(T0, T0 + LibraryRefresh.Every));
    }

    [Fact]
    public void AClockGoneBackIsDue()
    {
        Assert.True(LibraryRefresh.Due(T0, T0 - TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public void EveryPartIsChecked()
    {
        Assert.Equal([LibraryPart.Tracks, LibraryPart.Episodes, LibraryPart.Playlists], LibraryRefresh.Parts);
    }

    [Fact]
    public async Task TheSameEditionAsksOnePage()
    {
        var library = Held(Edition);
        var asked = new List<LibraryAsk>();

        var refreshed = await LibraryRefresh.RefreshAsync(library, LibraryPart.Tracks, ask =>
        {
            asked.Add(ask);
            return Task.FromResult(new LibraryAnswer(new LibraryTracks(ask.Page, 3, Edition, [Owned]), null));
        });

        Assert.Equal(RefreshOutcome.Unchanged, refreshed.Outcome);
        Assert.Equal([new LibraryAsk(LibraryPart.Tracks, 0)], asked);
        Assert.Equal([Owned, Streamed], library.Shelves.Tracks);
    }

    [Fact]
    public async Task ANewEditionIsGatheredWhole()
    {
        var library = Held(Edition);

        var refreshed = await LibraryRefresh.RefreshAsync(library, LibraryPart.Tracks, ask => Task.FromResult(
            new LibraryAnswer(new LibraryTracks(ask.Page, 2, Newer, ask.Page == 0 ? [Second] : [Owned]), null)));

        Assert.Equal(RefreshOutcome.Gathered, refreshed.Outcome);
        Assert.Equal(Newer, library.Edition(LibraryPart.Tracks));
        Assert.Equal([Second, Owned], library.Shelves.Tracks);
        Assert.Null(library.Item(HarborLights));
    }

    [Fact]
    public async Task NothingHeldIsGathered()
    {
        var library = new HeldLibrary();

        var refreshed = await LibraryRefresh.RefreshAsync(library, LibraryPart.Episodes, ask => Task.FromResult(
            new LibraryAnswer(new LibraryEpisodes(ask.Page, 1, Edition, [Episode]), null)));

        Assert.Equal(RefreshOutcome.Gathered, refreshed.Outcome);
        Assert.Equal([Episode], library.Shelves.Episodes);
    }

    [Fact]
    public async Task ATroubleKeepsWhatWasHeld()
    {
        var library = Held(Edition);

        var refreshed = await LibraryRefresh.RefreshAsync(library, LibraryPart.Tracks, _ => Task.FromResult(new LibraryAnswer(null, WaveTrouble.NoAnswer)));

        Assert.Equal(RefreshOutcome.Trouble, refreshed.Outcome);
        Assert.Equal(WaveTrouble.NoAnswer, refreshed.Trouble);
        Assert.Equal([Owned, Streamed], library.Shelves.Tracks);
        Assert.Equal(Edition, library.Edition(LibraryPart.Tracks));
    }

    [Fact]
    public async Task AGatheringCutShortKeepsWhatWasHeld()
    {
        var library = Held(Edition);

        var refreshed = await LibraryRefresh.RefreshAsync(library, LibraryPart.Tracks, ask => Task.FromResult(ask.Page == 0
            ? new LibraryAnswer(new LibraryTracks(0, 2, Newer, [Second]), null)
            : new LibraryAnswer(null, WaveTrouble.NoPhone)));

        Assert.Equal(RefreshOutcome.Trouble, refreshed.Outcome);
        Assert.Equal([Owned, Streamed], library.Shelves.Tracks);
    }

    private static HeldLibrary Held(string edition)
    {
        var library = new HeldLibrary();
        library.Hold(new GatheredPart(LibraryPart.Tracks, edition, LibraryShelves.Empty with { Tracks = [Owned, Streamed] }));
        return library;
    }
}
