using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// The Score card's approved board 4 (Dec 2026): a radio from a song. It starts with the song, then songs from the
/// library like it, by artist, genre and tempo and by the taste profile, never the same artist twice in a row, about
/// twenty-five at a time, adding more as it runs out. Invented songs and people.
/// </summary>
public class SongRadioTests
{
    private static Track Song(string id, string artist, string genre = "Folk", int bpm = 0, string? albumArtist = null,
        TrackAvailability availability = TrackAvailability.Local) =>
        new(id, "Song " + id, artist, "Album of " + artist, albumArtist ?? artist, 1, 1, genre,
            TimeSpan.FromSeconds(200), Bpm: bpm, Availability: availability);

    private static readonly Track Seed = Song("seed", "Wren Abbott", "Folk", 100);

    private static MusicCatalog Library(params Track[] tracks) => new([Seed, .. tracks]);

    private static IEnumerable<Track> Many(string artist, int count, string genre = "Folk", int bpm = 0) =>
        Enumerable.Range(0, count).Select(i => Song($"{artist}-{i}", artist, genre, bpm));

    [Fact]
    public void TheRadioStartsWithTheSong()
    {
        var radio = SongRadio.Start(Seed, Library([.. Many("Ada Morrow", 3)]), TasteProfile.Empty, new Random(1));

        Assert.Equal("seed", radio[0].Id);
    }

    [Fact]
    public void ItHoldsAboutTwentyFiveAtATime()
    {
        var library = Library([.. Many("Ada Morrow", 10), .. Many("Jonah Ware", 10), .. Many("The Fennels", 10),
            .. Many("Mara Lind", 10), .. Many("Owen Bright", 10), .. Many("Tess Hollow", 10)]);

        var radio = SongRadio.Start(Seed, library, TasteProfile.Empty, new Random(2));

        Assert.Equal(1 + SongRadio.Batch, radio.Count);
    }

    [Fact]
    public void NeverTheSameArtistTwiceInARow()
    {
        var library = Library([.. Many("Wren Abbott", 30), .. Many("Ada Morrow", 30), .. Many("Jonah Ware", 30)]);

        var radio = SongRadio.Start(Seed, library, TasteProfile.Empty, new Random(3));

        for (var i = 1; i < radio.Count; i++)
        {
            Assert.NotEqual(radio[i - 1].DisplayArtist, radio[i].DisplayArtist, StringComparer.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void MoreNeverRepeatsTheLastArtistOrAnySongAlreadyOnIt()
    {
        var library = Library([.. Many("Wren Abbott", 30), .. Many("Ada Morrow", 30), .. Many("Jonah Ware", 30)]);
        var first = SongRadio.Start(Seed, library, TasteProfile.Empty, new Random(4));

        var more = SongRadio.More(Seed, first, library, TasteProfile.Empty, new Random(5));

        Assert.NotEmpty(more);
        Assert.NotEqual(first[^1].DisplayArtist, more[0].DisplayArtist);
        Assert.Empty(more.Select(track => track.Id).Intersect(first.Select(track => track.Id)));
    }

    [Fact]
    public void NoArtistTakesOverTheRadio()
    {
        // Two artists only: the seed's own would otherwise fill every other slot.
        var library = Library([.. Many("Wren Abbott", 40), .. Many("Ada Morrow", 40), .. Many("Jonah Ware", 40, "Jazz")]);

        var radio = SongRadio.Start(Seed, library, TasteProfile.Empty, new Random(6));

        Assert.All(radio.GroupBy(track => track.DisplayArtist),
            artist => Assert.True(artist.Count() <= SongRadio.MostByOneArtist + (artist.Key == "Wren Abbott" ? 1 : 0)));
    }

    [Fact]
    public void ASongWithNothingInCommonIsNotOnIt()
    {
        var stranger = Song("x", "Jonah Ware", "Metal", 180);

        var radio = SongRadio.Start(Seed, Library(stranger, Song("y", "Ada Morrow")), TasteProfile.Empty, new Random(7));

        Assert.DoesNotContain(radio, track => track.Id == "x");
        Assert.Contains(radio, track => track.Id == "y");
    }

    [Fact]
    public void TheSameTempoCountsAsLikeness()
    {
        var near = Song("near", "Jonah Ware", "Rock", 103);
        var far = Song("far", "Ada Morrow", "Rock", 160);

        var radio = SongRadio.Start(Seed, Library(near, far), TasteProfile.Empty, new Random(8));

        Assert.Contains(radio, track => track.Id == "near");
        Assert.DoesNotContain(radio, track => track.Id == "far");
    }

    [Fact]
    public void TheTasteProfileLeansItTowardArtistsTheOwnerPlaysAndAwayFromWhatTheyAvoid()
    {
        var taste = new TasteProfile("Folk at night", [], [], ["Ada Morrow"], ["Folk"], ["Jonah Ware"], [], false, 12);

        var radio = SongRadio.Start(Seed, Library(Song("liked", "Jonah Ware", "Rock"), Song("avoided", "Ada Morrow")),
            taste, new Random(9));

        Assert.Contains(radio, track => track.Id == "liked");
        Assert.DoesNotContain(radio, track => track.Id == "avoided");
    }

    [Fact]
    public void AnUnplayableSongIsLeftOff()
    {
        var gone = Song("gone", "Ada Morrow", availability: TrackAvailability.Unavailable);

        var radio = SongRadio.Start(Seed, Library(gone), TasteProfile.Empty, new Random(10));

        Assert.Equal(["seed"], radio.Select(track => track.Id));
    }

    [Theory]
    [InlineData(0, 26, false)]
    [InlineData(20, 26, false)]
    [InlineData(21, 26, true)]
    [InlineData(25, 26, true)]
    public void ItAddsMoreAsItRunsOut(int index, int count, bool more) =>
        Assert.Equal(more, SongRadio.NeedsMore(index, count));

    [Fact]
    public void PlayingSaysWhereTheRadioCameFrom()
    {
        Assert.Equal("Radio from Harbour Light", RadioWords.Header("Harbour Light"));
        Assert.Equal("0:51 of 3:58 · song 2 of the radio",
            PlayingWords.Where(TimeSpan.FromSeconds(51), TimeSpan.FromSeconds(238), 1, 26, podcast: false, radio: true));
    }
}
