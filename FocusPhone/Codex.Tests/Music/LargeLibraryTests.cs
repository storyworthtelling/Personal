using System.Diagnostics;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>A library of tens of thousands of songs, half the owner's files and half streamed (owner, Jan 2027).</summary>
public class LargeLibraryTests
{
    private const int Each = 20_000;

    private static Track Song(string id, int n, TrackAvailability from) => new(
        id, $"Song {n} of the Tide", $"Artist {n % 900}", $"Album {n % 2_000}", $"Artist {n % 900}", n % 12, 1, "Folk",
        TimeSpan.FromSeconds(200 + n % 60), Availability: from);

    // Asking about every pair was four hundred million comparisons.
    [Fact]
    public void TwentyThousandFilesAndTwentyThousandStreamsGoTogetherQuickly()
    {
        var owned = Enumerable.Range(0, Each).Select(n => Song($"f{n}", n, TrackAvailability.Local)).ToList();
        var streamed = Enumerable.Range(Each / 2, Each).Select(n => Song($"s{n}", n, TrackAvailability.Streaming)).ToList();

        var clock = Stopwatch.StartNew();
        var merged = LibraryMerge.Merge(owned, streamed);
        var catalog = new MusicCatalog(merged);

        Assert.Equal(Each + Each / 2, merged.Count);
        Assert.Equal(merged.Count, catalog.Songs().Count);
        Assert.Same(catalog.Songs(), catalog.Songs());
        Assert.Equal("s25000", catalog.Song("s25000")!.Id);
        Assert.Null(catalog.Song("nobody"));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), $"took {clock.Elapsed}");
    }

    [Theory]
    [InlineData("Harbour Light", "Mara Lind", "HARBOUR LIGHT - 2011 Remaster", "Mara Lind, Sol", true)]
    [InlineData("Café", "Mara Lind", "Cafe", "mara lind", true)]
    [InlineData("(Interlude)", "Mara Lind", "(interlude)", "Mara Lind", true)]
    [InlineData("(Interlude)", "Mara Lind", "(Prelude)", "Mara Lind", false)]
    [InlineData("Harbour Light", "Mara Lind", "Harbour Light", "The Quiet Band", false)]
    [InlineData("", "Mara Lind", "", "Mara Lind", false)]
    public void TheIndexAnswersAsTheRuleDoes(string title, string artist, string otherTitle, string otherArtist, bool same)
    {
        var held = Song("a", 1, TrackAvailability.Local) with { Title = title, ArtistName = artist };
        var asked = Song("b", 1, TrackAvailability.Local) with { Title = otherTitle, ArtistName = otherArtist };

        Assert.Equal(same, TrackIdentity.SameSong(title, artist, otherTitle, otherArtist));
        Assert.Equal(same, new SongIndex([held]).Holds(asked));
    }

    [Fact]
    public void ALongListIsHandedOverFromALittleBeforeTheSongTapped()
    {
        var songs = Enumerable.Range(0, 5_000).Select(n => Song($"f{n}", n, TrackAvailability.Local)).ToList();

        foreach (var at in new[] { 0, 50, 2_500, 4_999 })
        {
            var (run, index) = PlayableRun.Around(songs, at);
            Assert.Equal(PlayableRun.Most, run.Count);
            Assert.Equal($"f{at}", run[index].Id);
        }

        var few = songs.Take(10).ToList();
        Assert.Equal((few, 3), PlayableRun.Around(few, 3));
    }
}
