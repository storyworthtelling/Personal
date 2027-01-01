using Codex.Domain.Audio;
using Codex.Domain.Car;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Car;

/// <summary>Score in the car (the owner's approved boards, Jan 2027): what each page shows, what a tap or a spoken ask plays, and the buttons.</summary>
public class CarTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 2, 8, 12, 0, TimeSpan.Zero);

    private static Track Song(string id, string title, string artist, string album, int number = 1, string genre = "Folk",
        TrackAvailability availability = TrackAvailability.Local) =>
        new(id, title, artist, album, artist, number, 1, genre, TimeSpan.FromMinutes(4), Availability: availability);

    private static Episode Talk(string id, string feed, string title, int daysAgo, string? audio = "https://example.com/a.mp3") =>
        new(id, feed, title, Now.AddDays(-daysAgo), TimeSpan.FromMinutes(40), audio);

    private static readonly Track[] Library =
    [
        Song("t1", "Harbour Light", "Mara Lind", "Harbour Light"),
        Song("t2", "Lantern Bay", "Mara Lind", "Harbour Light", 2),
        Song("t3", "Salt and Rope", "Mara Lind", "Harbour Light", 3),
        Song("t4", "Hedgerow", "Wren Calloway", "Field Notes", genre: "Jazz"),
        Song("t5", "Mile Ninety", "The Dry Counties", "Long Way West"),
        Song("t6", "Gone", "The Dry Counties", "Long Way West", 2, availability: TrackAvailability.Unavailable),
    ];

    private static CarShelf Shelf(
        IReadOnlyList<string>? music = null, IReadOnlyList<string>? podcasts = null,
        IReadOnlyCollection<PlaybackProgress>? progress = null, IReadOnlySet<string>? done = null) => new(
        new MusicCatalog(Library),
        [Playlist.Manual("p1", "Long drives", ["t5", "t1", "t6", "missing"]), Playlist.Manual("p2", "Empty", [])],
        [new("feed-sky", "Backyard Astronomy", Now, 0), new("feed-cup", "Second Cup", Now, 1), new("feed-none", "Quiet", Now, 2)],
        [
            Talk("e1", "feed-sky", "Comets you can see", 0), Talk("e2", "feed-sky", "The Long Winter Sky", 9),
            Talk("e3", "feed-cup", "What the baker knew", 1), Talk("e4", "feed-cup", "No sound", 2, audio: null),
            Talk("e5", "feed-gone", "Not followed", 0),
        ],
        done ?? new HashSet<string>(),
        music ?? [], podcasts ?? [], progress ?? []);

    private static PlaybackProgress At(string id, double minutes, double of, int hoursAgo) =>
        new(id, TimeSpan.FromMinutes(minutes), TimeSpan.FromMinutes(of), Now.AddHours(-hoursAgo));

    private static IReadOnlyList<string> Titles(IEnumerable<CarItem> items) => [.. items.Select(item => item.Title)];

    // ---- The pages ----

    [Fact]
    public void ThreeTabsAndEachOpens()
    {
        var tabs = CarBrowse.Children(Shelf(), CarIds.Root);

        Assert.Equal(["Now Playing", "Music", "Podcasts"], Titles(tabs));
        Assert.All(tabs, tab => Assert.True(tab.Opens && tab.Mark != CarMark.None));
        Assert.True(tabs.Count <= 4, "Android Auto shows four tabs at most.");
    }

    [Fact]
    public void NowPlayingShowsBothSidesWhereTheyStoppedThenWhatFollowsTheLastPlayed()
    {
        var shelf = Shelf(["t1", "t2", "t3"], ["e2", "e1"], [At("t2", 1, 4, 1), At("e2", 22, 40, 5)]);

        var page = CarBrowse.Children(shelf, CarIds.NowPlaying);

        Assert.Equal(["Lantern Bay", "The Long Winter Sky", "Salt and Rope"], Titles(page));
        Assert.Equal("Music · song 2 of 3", page[0].Subtitle);
        Assert.Equal(0.25, page[0].Heard);
        Assert.Equal("Podcast · 18 min left", page[1].Subtitle);
        Assert.Equal([CarBrowse.LeftOff, CarBrowse.LeftOff, CarBrowse.UpNext], page.Select(item => item.Group));
    }

    [Fact]
    public void NowPlayingWithThePodcastLastShowsTheEpisodesThatFollow()
    {
        var shelf = Shelf(["t1", "t2"], ["e2", "e1"], [At("t1", 1, 4, 9), At("e2", 22, 40, 1)]);

        Assert.Equal(["Harbour Light", "The Long Winter Sky", "Comets you can see"], Titles(CarBrowse.Children(shelf, CarIds.NowPlaying)));
    }

    [Fact]
    public void NothingStoredLeavesNowPlayingEmpty() => Assert.Empty(CarBrowse.Children(Shelf(), CarIds.NowPlaying));

    [Fact]
    public void MusicLeadsWithPlaylistsThatHaveSomethingToPlay()
    {
        var page = CarBrowse.Children(Shelf(), CarIds.Music);

        Assert.Equal(["Long drives", "Artists", "Albums", "Genres", "Shuffle all"], Titles(page));
        Assert.Equal("2 songs", page[0].Subtitle);
        Assert.False(page[^1].Opens);
    }

    [Fact]
    public void AnArtistOpensToTheirAlbumsAndAnAlbumToItsSongs()
    {
        var shelf = Shelf();
        var artist = CarBrowse.Children(shelf, CarIds.Artists).Single(item => item.Title == "Mara Lind");
        var inside = CarBrowse.Children(shelf, artist.Id);
        Assert.Equal(["Shuffle", "Harbour Light"], Titles(inside));

        Assert.Equal(["Shuffle", "Harbour Light", "Lantern Bay", "Salt and Rope"], Titles(CarBrowse.Children(shelf, inside[1].Id)));
    }

    [Fact]
    public void ASongThatCantPlayIsNowhere()
    {
        var shelf = Shelf(["t6", "t5"]);
        var album = CarIds.Of(CarIds.Album, "The Dry Counties", "Long Way West");

        Assert.Equal(["Mile Ninety"], Titles(CarBrowse.Children(shelf, album)));
        Assert.Equal(["t5"], shelf.Queue(CarSide.Music));
        Assert.DoesNotContain("Gone", Titles(CarBrowse.Search(shelf, "gone")));
    }

    [Fact]
    public void PodcastsAreTheNewestUnplayedThenTheShows()
    {
        var page = CarBrowse.Children(Shelf(done: new HashSet<string> { "e2" }), CarIds.Podcasts);

        Assert.Equal(["Comets you can see", "What the baker knew", "Backyard Astronomy", "Second Cup"], Titles(page));
        Assert.Equal("Backyard Astronomy · 40 min", page[0].Subtitle);
        Assert.Equal("1 new", page[2].Subtitle);
    }

    [Fact]
    public void AShowListsWhatIsNewAheadOfWhatIsPlayed()
    {
        var page = CarBrowse.Children(Shelf(done: new HashSet<string> { "e1" }), CarIds.Of(CarIds.Show, "feed-sky"));

        Assert.Equal(["The Long Winter Sky", "Comets you can see"], Titles(page));
        Assert.Equal(["New", "Played"], page.Select(item => item.Group));
    }

    [Fact]
    public void AnIdNobodyKnowsOpensNothing() => Assert.Empty(CarBrowse.Children(Shelf(), "something-else"));

    // ---- What a tap plays ----

    private static CarStart? Tap(CarShelf shelf, string id) => CarStarts.For(shelf, id, Now, new Random(1));

    [Fact]
    public void ASongPlaysThePageItWasOnFromThere()
    {
        var shelf = Shelf();
        var row = CarBrowse.Children(shelf, CarIds.Of(CarIds.Playlist, "p1")).Single(item => item.Title == "Harbour Light");

        var start = Tap(shelf, row.Id)!;

        Assert.Equal(["t5", "t1"], start.Ids);
        Assert.Equal(1, start.Index);
        Assert.True(start.Keeps);
    }

    [Fact]
    public void ASongFoundBySearchPlaysItsAlbumFromThere()
    {
        var shelf = Shelf();
        var row = CarBrowse.Search(shelf, "lantern").Single(item => item.Title == "Lantern Bay");

        var start = Tap(shelf, row.Id)!;

        Assert.Equal(["t1", "t2", "t3"], start.Ids);
        Assert.Equal(1, start.Index);
    }

    [Fact]
    public void AnEpisodeGoesAheadOfTheRunAndPicksUpWhereItWasLeft()
    {
        var shelf = Shelf(podcasts: ["e1", "e3"], progress: [At("e3", 20, 40, 5)]);

        var start = Tap(shelf, CarIds.Of(CarIds.Episode, "e3"))!;

        Assert.Equal(CarSide.Podcasts, start.Side);
        Assert.Equal(["e3", "e1"], start.Ids);
        Assert.Equal(TimeSpan.FromMinutes(20) - TimeSpan.FromSeconds(15), start.From);
    }

    [Fact]
    public void PickingUpAStoredRunStoresNothing()
    {
        var shelf = Shelf(["t1", "t2", "t3"], ["e2"], [At("t2", 1, 4, 1)]);

        var start = Tap(shelf, CarIds.Of(CarIds.Resume, nameof(CarSide.Music)))!;

        Assert.Equal((1, TimeSpan.FromMinutes(1), false), (start.Index, start.From, start.Keeps));
        Assert.Equal(start, CarStarts.Resume(shelf, Now)! with { Ids = start.Ids });
    }

    [Fact]
    public void UpNextJumpsAheadInTheSameRun()
    {
        var shelf = Shelf(["t1", "t2", "t3"], progress: [At("t1", 1, 4, 1)]);
        var row = CarBrowse.Children(shelf, CarIds.NowPlaying).Last();

        var start = Tap(shelf, row.Id)!;

        Assert.Equal(["t1", "t2", "t3"], start.Ids);
        Assert.Equal((2, TimeSpan.Zero, false), (start.Index, start.From, start.Keeps));
    }

    [Fact]
    public void ShuffleAllTakesEverythingThatPlays()
    {
        var start = Tap(Shelf(), CarIds.ShuffleAll)!;

        Assert.Equal(["t1", "t2", "t3", "t4", "t5"], start.Ids.Order());
        Assert.Equal(0, start.Index);
    }

    [Theory]
    [InlineData("song")]
    [InlineData("episode")]
    [InlineData("playlist")]
    [InlineData("next")]
    public void SomethingNoLongerThereStartsNothing(string kind) => Assert.Null(Tap(Shelf(), CarIds.Of(kind, "missing")));

    [Fact]
    public void ARadioNamesItsSongAndNeverRepeatsOne()
    {
        var start = CarStarts.Radio(Shelf(), "t1", TasteProfile.Empty, new Random(1))!;

        Assert.Equal("t1", start.Ids[0]);
        Assert.Equal("t1", start.RadioSeed);
        Assert.Equal(start.Ids.Count, start.Ids.Distinct().Count());
    }

    // ---- What a spoken ask plays ----

    private static CarStart? Say(string? words, CarShelf? shelf = null) =>
        CarStarts.Asked(shelf ?? Shelf(["t4"], progress: [At("t4", 1, 4, 1)]), new CarAsk(words), Now, new Random(1));

    [Fact]
    public void SayingNothingPicksUpWherePlayingStopped() => Assert.Equal(["t4"], Say(null)!.Ids);

    [Theory]
    [InlineData("long drives", "t5")]
    [InlineData("Lantern Bay", "t2")]
    [InlineData("Backyard Astronomy", "e1")]
    [InlineData("jazz", "t4")]
    [InlineData("Wren", "t4")]
    public void TheWordsFindWhatTheyName(string words, string first)
    {
        var start = Say(words)!;

        Assert.Equal(first, start.Ids[start.Index]);
    }

    [Fact]
    public void AnAlbumNamedLikeItsSongPlaysTheAlbumFromTheTop() =>
        Assert.Equal((0, 3), (Say("Harbour Light")!.Index, Say("Harbour Light")!.Ids.Count));

    [Fact]
    public void AnArtistByNamePlaysOnlyTheirs() => Assert.Equal(["t1", "t2", "t3"], Say("Mara Lind")!.Ids.Order());

    [Fact]
    public void TheSongTheAssistantMadeOutIsPlayed()
    {
        var start = CarStarts.Asked(Shelf(), new CarAsk("salt and rope by mara lind", Title: "Salt and Rope", Artist: "Mara Lind"), Now, new Random(1))!;

        Assert.Equal("t3", start.Ids[start.Index]);
    }

    [Fact]
    public void WordsThatNameNothingPlayNothing() => Assert.Null(Say("the weather tomorrow"));

    // ---- The buttons ----

    [Fact]
    public void ASongHasThePodcastShuffleAndRadio() => Assert.Equal(
        [CarAct.ToPodcasts, CarAct.Shuffle, CarAct.Radio],
        CarControls.For(CarSide.Music, other: true, shuffles: true, shuffled: false, 1).Select(button => button.Act));

    [Fact]
    public void AnEpisodeHasItsJumpsFirstAndSaysItsSpeed()
    {
        var buttons = CarControls.For(CarSide.Podcasts, other: true, shuffles: false, shuffled: false, 1.2f);

        Assert.Equal([CarAct.Back, CarAct.Forward, CarAct.ToMusic, CarAct.Speed], buttons.Select(button => button.Act));
        Assert.Equal("Speed 1.2x", buttons[^1].Words);
    }

    [Fact]
    public void TheOtherSideIsOfferedOnlyWithSomethingOnIt() => Assert.DoesNotContain(
        CarControls.For(CarSide.Music, other: false, shuffles: false, shuffled: false, 1),
        button => button.Act is CarAct.ToPodcasts or CarAct.Shuffle);

    [Theory]
    [InlineData(1.0f, 1.2f)]
    [InlineData(1.3f, 1.5f)]
    [InlineData(2.0f, 1.0f)]
    public void SpeedStepsThroughScoresOwn(float from, float to) => Assert.Equal(to, CarControls.NextSpeed(from));

    [Theory]
    [InlineData(5, -15, 0)]
    [InlineData(60, 30, 90)]
    [InlineData(2390, 30, 2400)]
    public void AJumpStaysInsideTheEpisode(int at, int by, int to) => Assert.Equal(
        TimeSpan.FromSeconds(to), CarControls.Jump(TimeSpan.FromSeconds(at), TimeSpan.FromMinutes(40), TimeSpan.FromSeconds(by)));

    // ---- Who may look, and what is written down ----

    [Theory]
    [InlineData("com.google.android.projection.gearhead", true)]
    [InlineData("com.google.android.googlequicksearchbox", true)]
    [InlineData("com.example.score", true)]
    [InlineData("com.example.nosy", false)]
    [InlineData(null, false)]
    public void OnlyTheCarAndItsAssistantSeeTheShelf(string? package, bool welcome) =>
        Assert.Equal(welcome, CarGuests.Welcome(package, "com.example.score"));

    [Fact]
    public void ALogLineNamesNothingPlayed()
    {
        var line = CarLog.Started(new(CarSide.Music, ["t1", "t2"], 1, TimeSpan.Zero, true), "a tap");

        Assert.Equal("CAR started music from a tap: 2 of 2", line);
    }
}
