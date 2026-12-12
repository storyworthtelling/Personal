namespace Codex.Domain.Post;

/// <summary>Where the full-size picture sits: its scale and the screen position of its top-left corner.</summary>
public readonly record struct PictureZoom(float Scale, float X, float Y);

/// <summary>
/// The full-size picture's geometry (Phase 2, release 1), kept off the device so it can be tested: fitted and centred
/// to begin with, pinched between fitted and <see cref="MaxZoom"/> times that with the point under the fingers held
/// still, never slid off the screen, and a double tap zooming in on a point or back to fitted.
/// </summary>
public sealed record ZoomFrame(float ViewWidth, float ViewHeight, float PictureWidth, float PictureHeight)
{
    public const float MaxZoom = 5f;

    /// <summary>How far a double tap zooms in, as a multiple of fitted.</summary>
    public const float TapZoom = 2.5f;

    private float FitScale => Math.Min(ViewWidth / PictureWidth, ViewHeight / PictureHeight);

    private bool Known => PictureWidth > 0 && PictureHeight > 0 && ViewWidth > 0 && ViewHeight > 0;

    public PictureZoom Fitted() => Known ? Clamp(new PictureZoom(FitScale, 0, 0)) : new PictureZoom(1f, 0f, 0f);

    public PictureZoom Pinch(PictureZoom now, float factor, float focusX, float focusY)
    {
        if (!Known)
        {
            return now;
        }
        var scale = Math.Clamp(now.Scale * factor, FitScale, FitScale * MaxZoom);
        var applied = scale / now.Scale;
        return Clamp(new PictureZoom(
            scale,
            focusX - (focusX - now.X) * applied,
            focusY - (focusY - now.Y) * applied));
    }

    public PictureZoom Pan(PictureZoom now, float dx, float dy) =>
        Known ? Clamp(now with { X = now.X + dx, Y = now.Y + dy }) : now;

    public PictureZoom DoubleTap(PictureZoom now, float x, float y)
    {
        if (!Known)
        {
            return now;
        }
        return now.Scale > FitScale * 1.01f
            ? Fitted()
            : Pinch(now, FitScale * TapZoom / now.Scale, x, y);
    }

    // Wider than the view, an edge stops at the view's edge; narrower, it stays centred. The same for height.
    private PictureZoom Clamp(PictureZoom zoom)
    {
        var width = PictureWidth * zoom.Scale;
        var height = PictureHeight * zoom.Scale;
        return zoom with
        {
            X = width <= ViewWidth ? (ViewWidth - width) / 2 : Math.Clamp(zoom.X, ViewWidth - width, 0),
            Y = height <= ViewHeight ? (ViewHeight - height) / 2 : Math.Clamp(zoom.Y, ViewHeight - height, 0),
        };
    }
}

/// <summary>How much to sample a picture down as it is decoded, so the longer side fits what the screen can draw.</summary>
public static class PictureSampling
{
    /// <summary>The largest texture side a phone can be relied on to draw.</summary>
    public const int MaxSide = 4096;

    public static int SampleFor(int width, int height, int maxSide)
    {
        var longer = Math.Max(width, height);
        var sample = 1;
        while (longer / sample > maxSide)
        {
            sample *= 2;
        }
        return sample;
    }
}
