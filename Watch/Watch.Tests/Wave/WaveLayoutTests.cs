using Watch.Domain.Dash;
using Watch.Domain.Design;
using Watch.Domain.Kit;
using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Now playing as the mockups draw it (screens-r1.html, Wave, round 2; A72): the wave across the face at 0.9 of the radius, the
/// title, the artist and the quiet line under it, the crown's look a little lower with the title in the artist's place, and the
/// edge mark lit for a moment after a skip. Fractions of the face's radius from its top, typed out as the mock writes them.
/// </summary>
public class WaveLayoutTests
{
    [Fact]
    public void ThePlacesAreTheMockups()
    {
        Assert.Equal(0.13, WaveLayout.TimeCentre, 9);
        Assert.Equal(0.9, WaveLayout.WaveCentre, 9);
        Assert.Equal(1.34, WaveLayout.TitleCentre, 9);
        Assert.Equal(1.5, WaveLayout.ArtistCentre, 9);
        Assert.Equal(1.74, WaveLayout.LineCentre, 9);
    }

    [Fact]
    public void LibrarySitsBetweenTheTimeAndTheWave()
    {
        // The landing page leads somewhere you can see (Phase 2, release 1): a Library entry over the wave, nothing else moved.
        Assert.Equal(0.36, WaveLayout.LibraryCentre, 9);
        var highest = WaveLayout.WaveCentre - WaveGeometry.Loudest - WaveGeometry.Stroke / 2;
        Assert.True(WaveLayout.LibraryCentre + WaveLayout.LibraryHeight / 2 < highest, $"The wave reaches {highest}, over Library.");
        Assert.True(WaveLayout.LibraryCentre - WaveLayout.LibraryHeight / 2 > WaveLayout.TimeCentre);
    }

    [Fact]
    public void TheCrownsLookIsTheMockups()
    {
        Assert.Equal(0.92, WaveLayout.CrownWaveCentre, 9);
        Assert.Equal(1.5, WaveLayout.CrownTitleCentre, 9);
        Assert.Equal(0.012, WaveLayout.GhostStroke, 9);
        Assert.Equal(TimeSpan.FromSeconds(1), WaveLayout.CrownHold);
    }

    [Fact]
    public void TheWordsSitUnderTheWave()
    {
        // The tallest wave never reaches the title.
        var lowest = WaveLayout.CrownWaveCentre + WaveGeometry.Loudest + WaveGeometry.Stroke / 2;
        Assert.True(lowest < WaveLayout.TitleCentre, $"The wave reaches {lowest}, under the title at {WaveLayout.TitleCentre}.");
        Assert.True(WaveLayout.TitleCentre < WaveLayout.ArtistCentre && WaveLayout.ArtistCentre < WaveLayout.LineCentre);
        Assert.True(WaveLayout.LineCentre < 2);
    }

    [Theory]
    [InlineData(WaveLayout.TitleCentre, WaveLayout.TextWidth)]
    [InlineData(WaveLayout.ArtistCentre, WaveLayout.TextWidth)]
    [InlineData(WaveLayout.LineCentre, WaveLayout.LineWidth)]
    [InlineData(WaveLayout.LibraryCentre, WaveLayout.LibraryWidth)]
    public void TheWordsFitTheRoundFace(double centre, double width)
    {
        // The width a line may run is inside the face at its height.
        var chord = 2 * Math.Sqrt(1 - Math.Pow(centre - 1, 2));
        Assert.True(width > 0 && width <= chord, $"{width} doesn't fit the face's {chord:F2} at {centre}.");
    }

    [Fact]
    public void ALitMarkFadesAsTheKitFades()
    {
        Assert.Equal(TimeSpan.FromMilliseconds(WatchTokens.Motion.FadeMs), WaveLayout.MarkHold);
    }

    [Fact]
    public void TheLightsAreTheMockups()
    {
        Assert.Equal(0.6, WatchTokens.Light.WaveLine, 9);
        Assert.Equal(0.8, WatchTokens.Light.WaveNeed, 9);
        Assert.Equal(0.6, WatchTokens.Light.WaveAway, 9);
        Assert.Equal(0.6, WatchTokens.Light.WaveGhost, 9);
        Assert.True(WatchTokens.Light.WaveNeed > WatchTokens.Light.WaveLine, "What stands in the way reads louder than the line.");
    }

    // ---- P14 C4: Browse, Up next and the Undo ring ----

    [Fact]
    public void BrowseIsTheMockups()
    {
        // mock: Browse, the first row at R × 0.4 and one every R × 0.22.
        Assert.Equal(0.4, WaveLayout.BrowseFirst, 9);
        Assert.Equal(0.22, WaveLayout.BrowsePitch, 9);
    }

    [Fact]
    public void UpNextIsTheMockups()
    {
        // mock: Podcasts, "Up next" at R × 0.3, the rows from R × 0.62 one every R × 0.36, the quieter line R × 1.4 wide.
        Assert.Equal(0.3, WaveLayout.ListTitleCentre, 9);
        Assert.Equal(0.62, WaveLayout.ListFirst, 9);
        Assert.Equal(0.36, WaveLayout.ListPitch, 9);
        Assert.Equal(1.4, WaveLayout.ListWidth, 9);
    }

    [Fact]
    public void TheUndoRingSitsAsDashsDoes()
    {
        // mock: Filed, with Undo, the one drawing of the ring; Wave's removal draws it in the same places.
        Assert.Equal(DashLayout.UndoGlyphCentre, WaveLayout.UndoGlyphCentre, 9);
        Assert.Equal(DashLayout.UndoTitleCentre, WaveLayout.UndoTitleCentre, 9);
        Assert.Equal(DashLayout.UndoPromptCentre, WaveLayout.UndoPromptCentre, 9);
    }
    // ---- P14 C5: the Now playing tile (mock: Tile: Now playing) ----

    [Fact]
    public void TheTilesPlacesAreTheMockups()
    {
        Assert.Equal(0.95, WaveLayout.TileWaveCentre, 9);
        Assert.Equal(1.42, WaveLayout.TileTitleCentre, 9);
        Assert.Equal(1.6, WaveLayout.TileLineCentre, 9);
        Assert.Equal(1.2, WaveLayout.TileTextWidth, 9);
    }

    [Fact]
    public void TheTilesWaveIsItsOwnTapAndSitsAboveTheTitle()
    {
        var highest = WaveLayout.TileWaveCentre - WaveGeometry.Loudest;
        var lowest = WaveLayout.TileWaveCentre + WaveGeometry.Loudest + WaveGeometry.Stroke / 2;

        Assert.True(lowest < WaveLayout.TileTitleCentre);
        Assert.True(WaveLayout.TileBandTop <= highest && WaveLayout.TileBandBottom >= lowest);
        Assert.True(WaveLayout.TileBandBottom < WaveLayout.TileTitleCentre);
        Assert.True(WaveLayout.TileTitleCentre < WaveLayout.TileLineCentre);
    }
}
