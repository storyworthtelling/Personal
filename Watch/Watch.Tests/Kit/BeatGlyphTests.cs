using Watch.Domain.Kit;

namespace Watch.Tests.Kit;

/// <summary>Beat's glyph (WD §3; mock: glyph("Beat")): one heartbeat trace, flat, up, down through the middle and flat again.</summary>
public class BeatGlyphTests
{
    [Fact]
    public void BeatsGlyphIsTheMockups()
    {
        Assert.Equal([(0.22, 0.52), (0.4, 0.52), (0.47, 0.32), (0.55, 0.7), (0.61, 0.52), (0.78, 0.52)], GlyphGeometry.BeatTrace);
        Assert.Equal(0.075, GlyphGeometry.BeatStroke, 9);
    }

    [Fact]
    public void TheTraceRunsLeftToRightAndStaysInside()
    {
        var trace = GlyphGeometry.BeatTrace;

        Assert.True(trace.Zip(trace.Skip(1)).All(pair => pair.First.X < pair.Second.X));
        Assert.All(trace, point => Assert.InRange(point.Y, 0.2, 0.8));
        Assert.Equal(1, trace[0].X + trace[^1].X, 9);
    }
}
