namespace Watch.Domain.Dash;

/// <summary>
/// Where a photo's whole picture sits on the round glass (Release 2; mock: The whole picture): fitted so its corners stay
/// inside <see cref="Reach"/> of the radius about a centre a little above the middle, leaving the caption room beneath it
/// at <see cref="CaptionCentre"/>. All in fractions of the radius, 0 at the top or left edge, 2 at the bottom or right.
/// </summary>
public static class WholePhotoFrame
{
    /// <summary>How far from the picture's centre its corners may reach.</summary>
    public const double Reach = 0.8;

    /// <summary>The picture's centre, down from the top.</summary>
    public const double CentreY = 0.9;

    /// <summary>Who sent it and when, under the picture.</summary>
    public const double CaptionCentre = 1.78;

    /// <summary>The picture's box for a photo <paramref name="aspect"/> (width over height) wide.</summary>
    public static WholeFrame Fit(double aspect)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(aspect, 0);
        var diagonal = 2 * Reach;
        var height = diagonal / Math.Sqrt(1 + aspect * aspect);
        return new WholeFrame(1, CentreY, height * aspect, height);
    }
}

/// <summary>A picture's box: its centre and size, in fractions of the radius.</summary>
public readonly record struct WholeFrame(double CentreX, double CentreY, double Width, double Height);

/// <summary>
/// How far the crown has zoomed a whole photo and where a finger has moved it (Release 2; mock: Zoomed in). The scale runs
/// from 1 (the whole picture) to <see cref="MostScale"/>; a pan is in fractions of the picture's own box, and kept so the
/// picture's edge never comes inside its frame. Turning back to the whole picture centres it again.
/// </summary>
public readonly record struct PhotoZoom(double Scale, double PanX, double PanY)
{
    /// <summary>The closest the crown zooms.</summary>
    public const double MostScale = 4;

    /// <summary>How much one unit of the crown's turn zooms: a scale step of a quarter, multiplied.</summary>
    public const double PerTurn = 1.25;

    public static PhotoZoom Whole { get; } = new(1, 0, 0);

    /// <summary>How far in, from 0 (whole) to 1 (closest), for the arc at the glass's edge.</summary>
    public double Depth => (Math.Log(Scale) / Math.Log(MostScale));

    /// <summary>The crown turned by <paramref name="units"/>: forward zooms in, back zooms out.</summary>
    public PhotoZoom Turned(double units)
    {
        var scale = Math.Clamp(Scale * Math.Pow(PerTurn, units), 1, MostScale);
        return scale <= 1 ? Whole : Kept(scale, PanX, PanY);
    }

    /// <summary>A finger moved by <paramref name="dx"/> and <paramref name="dy"/> of the picture's box.</summary>
    public PhotoZoom Dragged(double dx, double dy) => Scale <= 1 ? Whole : Kept(Scale, PanX + dx, PanY + dy);

    // The picture, scaled, may move until its edge meets the frame's: half of what it outgrew, either way.
    private static PhotoZoom Kept(double scale, double panX, double panY)
    {
        var most = (scale - 1) / 2;
        return new PhotoZoom(scale, Math.Clamp(panX, -most, most), Math.Clamp(panY, -most, most));
    }
}
