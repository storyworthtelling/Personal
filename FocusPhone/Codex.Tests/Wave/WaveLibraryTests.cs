using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's library on the wrist (P14 C2, A17, A19, A73): the one merged library Score shows, in the catalogue's order, a
/// page at a time with an edition; a streamed track differs from an owned one by its flag alone; every item by its digest,
/// names one line and cut to the wire.
/// </summary>
public class WaveLibraryTests
{
    private static LibraryTracks TracksPage(WaveLibrary library, int page = 0) =>
        Assert.IsType<LibraryTracks>(library.Page(new LibraryAsk(LibraryPart.Tracks, page)));

    [Fact]
    public void TheLibraryIsTheMergedOneInScoresOrder()
    {
        var page = TracksPage(Library());

        Assert.Equal(["Field Notes", "Harbor Lights", "Hidden Song", "Low Tide"], page.Tracks.Select(track => track.Title));
        Assert.Equal(0, page.Page);
        Assert.Equal(1, page.Pages);
    }

    [Fact]
    public void AStreamedTrackDiffersOnlyByItsFlag()
    {
        var page = TracksPage(Library());

        Assert.Equal([false, true, false, false], page.Tracks.Select(track => track.Phone));
    }

    [Fact]
    public void ATrackCarriesItsTags()
    {
        var track = TracksPage(Library()).Tracks[0];

        Assert.Equal(
            new WaveTrack(WaveIds.Track(FieldNotesFile), "Field Notes", "The Juniper Trio", "Low Country", "The Juniper Trio", "Folk", 1, 1,
                TimeSpan.FromSeconds(222), 118, Phone: false),
            track);
    }

    [Fact]
    public void APulledTrackAndAStreamOfAnOwnedSongAreLeftOut()
    {
        var library = Library();

        Assert.DoesNotContain(TracksPage(library).Tracks, track => track.Title == "Gone Song");
        Assert.Single(TracksPage(library).Tracks, track => track.Title == "Field Notes");
        Assert.Null(library.Item(PulledId));
        Assert.Null(library.Track(WaveIds.Track(PulledId)));
    }

    [Fact]
    public void TagsAreOneLineAndCutToTheWire()
    {
        var lengthy = string.Concat(Enumerable.Repeat("Wave ", 40));
        var odd = FieldNotes with { Title = "Field\nNotes\t" + lengthy, ArtistName = new string('é', 79) + "😀x", Genre = "Folk\u0007" };

        var track = TracksPage(new WaveLibrary(Shelf(owned: [odd], saved: []))).Tracks[0];

        Assert.DoesNotContain('\n', track.Title);
        Assert.DoesNotContain('\t', track.Title);
        Assert.True(track.Title.Length <= WaveLimits.Title);
        Assert.StartsWith("Field Notes Wave", track.Title, StringComparison.Ordinal);
        Assert.True(track.Artist.Length <= WaveLimits.Name);
        Assert.False(char.IsHighSurrogate(track.Artist[^1]));
        Assert.Equal("Folk", track.Genre);
    }

    [Fact]
    public void BlankTagsStayBlankForTheWristsOwnWords()
    {
        var blank = FieldNotes with { Title = "  ", ArtistName = "", AlbumName = "", AlbumArtist = "", Genre = "" };

        var track = TracksPage(new WaveLibrary(Shelf(owned: [blank], saved: []))).Tracks[0];

        Assert.Equal(("", "", "", "", ""), (track.Title, track.Artist, track.Album, track.AlbumArtist, track.Genre));
    }

    [Fact]
    public void NumbersOutsideTheWireAreUnknownOrHeld()
    {
        var odd = FieldNotes with { TrackNumber = 1200, DiscNumber = 150, Bpm = 450, Duration = TimeSpan.FromHours(30) };
        var negative = LowTide with { TrackNumber = -1, DiscNumber = -2, Bpm = -5, Duration = TimeSpan.FromSeconds(-3) };

        var tracks = TracksPage(new WaveLibrary(Shelf(owned: [odd, negative], saved: []))).Tracks;

        Assert.Equal((0, 0, 0, WaveLimits.Length), (tracks[0].Number, tracks[0].Disc, tracks[0].Bpm, tracks[0].Length));
        Assert.Equal((0, 0, 0, TimeSpan.Zero), (tracks[1].Number, tracks[1].Disc, tracks[1].Bpm, tracks[1].Length));
    }

    [Fact]
    public void TracksComeFortyAPage()
    {
        var library = new WaveLibrary(Shelf(owned: [.. Enumerable.Range(0, 85).Select(Numbered)], saved: []));

        Assert.Equal(3, library.Pages(LibraryPart.Tracks));
        Assert.Equal(WaveLimits.TracksPerPage, TracksPage(library, 0).Tracks.Count);
        Assert.Equal(5, TracksPage(library, 2).Tracks.Count);
        Assert.Equal("Song 00080", TracksPage(library, 2).Tracks[0].Title);
        Assert.All(Enumerable.Range(0, 3), page => Assert.Equal(3, TracksPage(library, page).Pages));
        Assert.Null(library.Page(new LibraryAsk(LibraryPart.Tracks, 3)));
    }

    [Fact]
    public void AnEmptyLibraryIsOneEmptyPage()
    {
        var library = new WaveLibrary(new ScoreShelf([], [], [], [], [], []));

        foreach (var part in Enum.GetValues<LibraryPart>())
        {
            Assert.Equal(1, library.Pages(part));
        }
        Assert.Empty(TracksPage(library).Tracks);
        Assert.Empty(Assert.IsType<LibraryPlaylists>(library.Page(new LibraryAsk(LibraryPart.Playlists, 0))).Playlists);
        Assert.Empty(Assert.IsType<LibraryEpisodes>(library.Page(new LibraryAsk(LibraryPart.Episodes, 0))).Episodes);
    }

    [Fact]
    public void ThePagesShareAnEditionThatMovesWithTheLibrary()
    {
        var many = Enumerable.Range(0, 85).Select(Numbered).ToList();
        var library = new WaveLibrary(Shelf(owned: many, saved: []));
        var again = new WaveLibrary(Shelf(owned: many, saved: []));
        var renamed = new WaveLibrary(Shelf(owned: [.. many.Skip(1), many[0] with { Title = "Renamed" }], saved: []));

        var edition = TracksPage(library, 0).Edition;
        Assert.True(WaveIds.IsEdition(edition));
        Assert.Equal(edition, TracksPage(library, 2).Edition);
        Assert.Equal(edition, TracksPage(again, 1).Edition);
        Assert.NotEqual(edition, TracksPage(renamed, 0).Edition);
    }

    [Fact]
    public void APlaylistNamesItsTracksByIdInItsOrder()
    {
        var page = Assert.IsType<LibraryPlaylists>(Library().Page(new LibraryAsk(LibraryPart.Playlists, 0)));

        var playlist = Assert.Single(page.Playlists);
        Assert.Equal(WaveIds.Playlist("road-trip"), playlist.Id);
        Assert.Equal("Road trip", playlist.Name);
        Assert.Equal([WaveIds.Track(LowTideFile), WaveIds.Track(FieldNotesFile), WaveIds.Track(HarborLightsId)], playlist.Tracks);
    }

    [Fact]
    public void ARulesPlaylistIsReadFromTheLibrary()
    {
        var rules = Playlist.FromRules("folk", "Folk", new PlaylistRules(RuleMatch.All, [new PlaylistRule(TrackField.Genre, RuleOperator.Is, "Folk")]));

        var page = Assert.IsType<LibraryPlaylists>(new WaveLibrary(Shelf(playlists: [rules])).Page(new LibraryAsk(LibraryPart.Playlists, 0)));

        // Every Folk track of the merged library, the pulled and the duplicated streams not among them.
        string[] folk = [WaveIds.Track(FieldNotesFile), WaveIds.Track(HiddenId), WaveIds.Track(LowTideFile)];
        Assert.Equal(folk.Order(StringComparer.Ordinal), Assert.Single(page.Playlists).Tracks.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void PlaylistsComeFiveAPageAndANamelessOneIsLeftOut()
    {
        var lists = Enumerable.Range(0, 11).Select(n => Playlist.Manual($"list-{n}", $"List {n}", [FieldNotesFile]))
            .Append(Playlist.Manual("blank", " \n ", [FieldNotesFile]))
            .ToList();

        var library = new WaveLibrary(Shelf(playlists: lists));

        Assert.Equal(3, library.Pages(LibraryPart.Playlists));
        Assert.Single(Assert.IsType<LibraryPlaylists>(library.Page(new LibraryAsk(LibraryPart.Playlists, 2))).Playlists);
        Assert.DoesNotContain(
            Enumerable.Range(0, 3).SelectMany(page => Assert.IsType<LibraryPlaylists>(library.Page(new LibraryAsk(LibraryPart.Playlists, page))).Playlists),
            playlist => playlist.Name.Trim().Length == 0);
    }

    [Fact]
    public void ALongPlaylistIsCutInItsOwnOrder()
    {
        var many = Enumerable.Range(0, 600).Select(Numbered).ToList();
        var list = Playlist.Manual("long", "Long", [.. many.Select(track => track.Id)]);

        var page = Assert.IsType<LibraryPlaylists>(new WaveLibrary(Shelf(owned: many, saved: [], playlists: [list])).Page(new LibraryAsk(LibraryPart.Playlists, 0)));

        var tracks = Assert.Single(page.Playlists).Tracks;
        Assert.Equal(WaveLimits.PlaylistTracks, tracks.Count);
        Assert.Equal(WaveIds.Track(many[0].Id), tracks[0]);
    }

    [Fact]
    public void EpisodesAreTheSubscribedShowsNewestFirst()
    {
        var page = Assert.IsType<LibraryEpisodes>(Library().Page(new LibraryAsk(LibraryPart.Episodes, 0)));

        Assert.Equal(["Episode 42", "Bread, again", "Episode 41"], page.Episodes.Select(episode => episode.Title));
    }

    [Fact]
    public void AnEpisodeSaysItsShowItsLengthAndWhetherItIsDone()
    {
        var episodes = Assert.IsType<LibraryEpisodes>(Library().Page(new LibraryAsk(LibraryPart.Episodes, 0))).Episodes;

        Assert.Equal(
            new WaveEpisode(WaveIds.Episode("lf-42"), WaveIds.Show(LongFieldFeed), "The Long Field", "Episode 42", Episode42.PublishedUtc,
                TimeSpan.FromMinutes(52), Played: false),
            episodes[0]);
        Assert.Equal(TimeSpan.Zero, episodes[1].Length);
        Assert.True(episodes[2].Played);
    }

    [Fact]
    public void EpisodesComeFiftyAPage()
    {
        var many = Enumerable.Range(0, 120)
            .Select(n => new Episode($"lf-{n}", LongFieldFeed, $"Part {n}", T0.AddHours(-n), null, $"https://feeds.example.com/audio/{n}.mp3"))
            .ToList();

        var library = new WaveLibrary(Shelf(episodes: many));

        Assert.Equal(3, library.Pages(LibraryPart.Episodes));
        Assert.Equal(20, Assert.IsType<LibraryEpisodes>(library.Page(new LibraryAsk(LibraryPart.Episodes, 2))).Episodes.Count);
    }

    [Fact]
    public void TheIndexFindsEachWay()
    {
        var library = Library();

        Assert.Equal(FieldNotes.Id, library.Track(WaveIds.Track(FieldNotesFile))?.Id);
        Assert.Equal(Episode42, library.Episode(WaveIds.Episode("lf-42")));
        Assert.Equal((WaveMedium.Music, WaveIds.Track(FieldNotesFile)), library.Item(FieldNotesFile));
        Assert.Equal((WaveMedium.Podcast, WaveIds.Episode("lf-42")), library.Item("lf-42"));
        Assert.Equal(HarborLightsId, library.MediaId(WaveMedium.Music, WaveIds.Track(HarborLightsId)));
        Assert.Equal("lf-42", library.MediaId(WaveMedium.Podcast, WaveIds.Episode("lf-42")));
        Assert.Null(library.MediaId(WaveMedium.Podcast, WaveIds.Track(FieldNotesFile)));
        Assert.Null(library.Item("lf-trailer"));
        Assert.Null(library.Item(null));
        Assert.Null(library.Item("gone-1"));
    }

    [Fact]
    public void OnlyAStreamedTrackPlaysOnThePhoneAlone()
    {
        var library = Library();

        Assert.True(library.PlaysOnPhoneOnly(WaveIds.Track(HarborLightsId)));
        Assert.False(library.PlaysOnPhoneOnly(WaveIds.Track(FieldNotesFile)));
        Assert.False(library.PlaysOnPhoneOnly(WaveIds.Episode("lf-42")));
        Assert.Equal(TimeSpan.FromSeconds(95), library.Length(WaveIds.Track(HiddenId)));
        Assert.Equal(TimeSpan.FromMinutes(52), library.Length(WaveIds.Episode("lf-42")));
        Assert.Null(library.Length(WaveIds.Episode("ks-bread")));
    }

    [Fact]
    public void EveryPageReadsBackOnTheWire()
    {
        var lengthy = new string('ü', 200);
        var many = Enumerable.Range(0, 45).Select(n => Numbered(n) with { Title = lengthy + n, ArtistName = lengthy, AlbumName = lengthy, AlbumArtist = lengthy, Genre = lengthy }).ToList();
        var lists = Enumerable.Range(0, 6).Select(n => Playlist.Manual($"l{n}", lengthy, [.. many.Select(track => track.Id)])).ToList();
        var library = new WaveLibrary(Shelf(owned: many, saved: [], playlists: lists));

        foreach (var part in Enum.GetValues<LibraryPart>())
        {
            for (var page = 0; page < library.Pages(part); page++)
            {
                var message = library.Page(new LibraryAsk(part, page))!;
                var bytes = WaveCodec.Encode(message);
                Assert.InRange(bytes.Length, 1, WaveLimits.MaxBytes);
                Assert.True(WaveCodec.Decode(WatchIdentity.WaveLibraryPath, bytes).Accepted, $"{part} page {page}");
            }
        }
    }
}
