using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The full-size picture in Post: it opens fitted and centred, pinches between fitted and five times that, keeps the
/// point under the fingers still, never slides off the screen, and a double tap zooms in on a point or back out.
/// </summary>
public class PictureZoomTests
{
    // A 1000 x 500 picture in a 500 x 1000 view fits at half size, centred top to bottom.
    private static readonly ZoomFrame Frame = new(ViewWidth: 500, ViewHeight: 1000, PictureWidth: 1000, PictureHeight: 500);

    [Fact]
    public void ItOpensFittedAndCentred()
    {
        var fitted = Frame.Fitted();

        Assert.Equal(0.5f, fitted.Scale, 3);
        Assert.Equal(0f, fitted.X, 3);
        Assert.Equal(375f, fitted.Y, 3);
    }

    [Fact]
    public void APinchKeepsThePointUnderTheFingersStill()
    {
        var zoomed = Frame.Pinch(Frame.Fitted(), factor: 2f, focusX: 250, focusY: 500);

        Assert.Equal(1f, zoomed.Scale, 3);
        // The picture point under the focus (500, 250) stays at (250, 500).
        Assert.Equal(250f, zoomed.X + 500 * zoomed.Scale, 2);
        Assert.Equal(500f, zoomed.Y + 250 * zoomed.Scale, 2);
    }

    [Fact]
    public void APinchStopsAtFittedAndAtFiveTimesFitted()
    {
        Assert.Equal(0.5f, Frame.Pinch(Frame.Fitted(), 0.2f, 250, 500).Scale, 3);
        Assert.Equal(2.5f, Frame.Pinch(Frame.Fitted(), 40f, 250, 500).Scale, 3);
    }

    [Fact]
    public void APanNeverSlidesThePictureOffTheScreen()
    {
        var zoomed = Frame.Pinch(Frame.Fitted(), 2f, 250, 500);

        var dragged = Frame.Pan(zoomed, dx: 5000, dy: 5000);

        // Wider than the view: its left edge stops at the view's. Shorter than the view: it stays centred.
        Assert.Equal(0f, dragged.X, 3);
        Assert.Equal(250f, dragged.Y, 3);

        var other = Frame.Pan(zoomed, dx: -5000, dy: 0);
        Assert.Equal(500f - 1000f, other.X, 3);
    }

    [Fact]
    public void ADoubleTapZoomsInOnAPointThenBackOut()
    {
        var zoomed = Frame.DoubleTap(Frame.Fitted(), x: 250, y: 500);

        Assert.True(zoomed.Scale > Frame.Fitted().Scale);
        Assert.Equal(Frame.Fitted(), Frame.DoubleTap(zoomed, 250, 500));
    }

    [Fact]
    public void ANewPicturesSizeIsUnknownUntilDecoded()
    {
        var empty = new ZoomFrame(500, 1000, 0, 0);

        Assert.Equal(new PictureZoom(1f, 0f, 0f), empty.Fitted());
    }

    // Decoding is sampled so the longer side stays inside what the screen can draw, by powers of two.
    [Theory]
    [InlineData(4000, 3000, 4096, 1)]
    [InlineData(8000, 6000, 4096, 2)]
    [InlineData(3000, 16500, 4096, 8)]
    [InlineData(0, 0, 4096, 1)]
    public void DecodingIsSampledToWhatCanBeDrawn(int width, int height, int maxSide, int sample)
    {
        Assert.Equal(sample, PictureSampling.SampleFor(width, height, maxSide));
    }
}
