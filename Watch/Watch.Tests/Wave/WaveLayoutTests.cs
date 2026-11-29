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
}
