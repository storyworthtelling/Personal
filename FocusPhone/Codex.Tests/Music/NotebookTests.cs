using Codex.Domain.Design;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// Score's notebook (the owner's approved mock-up, Dec 2026): the page is score paper, a cover is a
/// clipping taped on a little askew, and Playing says where you are in pencil.
/// </summary>
public class NotebookTests
{
    // ---- Score paper ----

    [Fact]
    public void AStaveIsFiveLinesAnEvenGapApart()
    {
        var lines = ScorePaper.Lines(heightPx: 200, pxPerDp: 1);

        var first = lines.Take(ScorePaper.LinesPerStave).ToArray();
        Assert.Equal(DesignTokens.Notebook.StaveTopDp, first[0]);
        for (var i = 1; i < first.Length; i++)
        {
            Assert.Equal(DesignTokens.Notebook.StaveLineGapDp, first[i] - first[i - 1]);
        }
    }

    [Fact]
    public void StavesRepeatDownThePageAtTheirPeriod()
    {
        var lines = ScorePaper.Lines(heightPx: 400, pxPerDp: 1);

        Assert.Equal(DesignTokens.Notebook.StavePeriodDp, lines[ScorePaper.LinesPerStave] - lines[0]);
        Assert.Equal(0, lines.Count % ScorePaper.LinesPerStave);
    }

    [Fact]
    public void NoLineIsDrawnPastThePageOrAStaveCutShort()
    {
        // Room for one whole stave and the top two lines of the next: the next is left off whole.
        var height = DesignTokens.Notebook.StaveTopDp + DesignTokens.Notebook.StavePeriodDp + 10;

        var lines = ScorePaper.Lines(height, pxPerDp: 1);

        Assert.Equal(ScorePaper.LinesPerStave, lines.Count);
        Assert.All(lines, y => Assert.True(y < height));
    }

    [Fact]
    public void LinesScaleWithTheScreensDensity()
    {
        var dp = ScorePaper.Lines(heightPx: 300, pxPerDp: 1);
        var px = ScorePaper.Lines(heightPx: 900, pxPerDp: 3);

        Assert.Equal(dp.Select(y => y * 3), px);
    }

    [Fact]
    public void AnEmptyPageHasNoLines() => Assert.Empty(ScorePaper.Lines(0, 2));

    // ---- Clippings ----

    [Fact]
    public void AClippingKeepsItsTiltForTheSameKey() =>
        Assert.Equal(Clipping.Tilt("Wren Abbott|Lighthouse Hours"), Clipping.Tilt("Wren Abbott|Lighthouse Hours"));

    [Fact]
    public void EveryTiltIsAskewButSlight()
    {
        foreach (var key in Enumerable.Range(0, 400).Select(i => $"album {i}"))
        {
            var tilt = Math.Abs(Clipping.Tilt(key));
            Assert.InRange(tilt, DesignTokens.Notebook.ClippingTiltMinDegrees, DesignTokens.Notebook.ClippingTiltMaxDegrees);
        }
    }

    [Fact]
    public void ClippingsLeanBothWays()
    {
        var tilts = Enumerable.Range(0, 100).Select(i => Clipping.Tilt($"album {i}")).ToArray();

        Assert.Contains(tilts, tilt => tilt < 0);
        Assert.Contains(tilts, tilt => tilt > 0);
    }

    [Fact]
    public void NoKeyIsStillAClipping() =>
        Assert.InRange(Math.Abs(Clipping.Tilt(null)), DesignTokens.Notebook.ClippingTiltMinDegrees, DesignTokens.Notebook.ClippingTiltMaxDegrees);

    // ---- Where you are ----

    [Fact]
    public void ASongSaysItsClockAndItsPlaceOnTheAlbum() =>
        Assert.Equal("1:42 of 4:05 · song 3 of 11",
            PlayingWords.Where(TimeSpan.FromSeconds(102), TimeSpan.FromSeconds(245), index: 2, count: 11, podcast: false));

    [Fact]
    public void AnEpisodeSaysItsClockAndItsPlaceInTheQueue() =>
        Assert.Equal("12:04 of 51:00 · episode 1 of 3",
            PlayingWords.Where(TimeSpan.FromSeconds(724), TimeSpan.FromMinutes(51), index: 0, count: 3, podcast: true));

    [Fact]
    public void OneThingQueuedSaysOnlyItsClock() =>
        Assert.Equal("0:05 of 3:00",
            PlayingWords.Where(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(3), index: 0, count: 1, podcast: false));

    [Fact]
    public void ALengthNotYetKnownSaysOnlyHowFarIn() =>
        Assert.Equal("0:05 · song 2 of 4",
            PlayingWords.Where(TimeSpan.FromSeconds(5), TimeSpan.Zero, index: 1, count: 4, podcast: false));

    [Fact]
    public void TheLineUnderTheHeaderNamesWhereItComesFrom()
    {
        Assert.Equal("From Lighthouse Hours", PlayingWords.From("Lighthouse Hours"));
        Assert.Null(PlayingWords.From("  "));
        Assert.Null(PlayingWords.From(null));
    }

    // ---- Up next ----

    [Fact]
    public void UpNextIsTheNextThreeAfterTheOnePlaying() =>
        Assert.Equal([3, 4, 5], UpNext.Indexes(current: 2, count: 11));

    [Fact]
    public void UpNextStopsAtTheEndOfTheQueue() =>
        Assert.Equal([10], UpNext.Indexes(current: 9, count: 11));

    [Fact]
    public void TheLastSongHasNothingUpNext() =>
        Assert.Empty(UpNext.Indexes(current: 10, count: 11));

    [Fact]
    public void NothingPlayingHasNothingUpNext() =>
        Assert.Empty(UpNext.Indexes(current: -1, count: 0));
}

public class CatalogArtTests
{
    private static Track Song(string id, string album, string? art) =>
        new(id, "Song " + id, "Wren Abbott", album, "Wren Abbott", 1, 1, "Folk", TimeSpan.FromMinutes(3), art);

    [Fact]
    public void ASongsArtIsItsOwn()
    {
        var catalog = new MusicCatalog([Song("a", "Lighthouse Hours", "/covers/a.jpg")]);

        Assert.Equal("/covers/a.jpg", catalog.ArtRefFor("a"));
    }

    [Fact]
    public void ASongWithoutArtTakesItsAlbums()
    {
        var catalog = new MusicCatalog([Song("a", "Lighthouse Hours", null), Song("b", "Lighthouse Hours", "/covers/b.jpg")]);

        Assert.Equal("/covers/b.jpg", catalog.ArtRefFor("a"));
    }

    [Fact]
    public void AnUnknownOrMissingIdHasNoArt()
    {
        var catalog = new MusicCatalog([Song("a", "Lighthouse Hours", "/covers/a.jpg")]);

        Assert.Null(catalog.ArtRefFor("episode-7"));
        Assert.Null(catalog.ArtRefFor(null));
    }
}
