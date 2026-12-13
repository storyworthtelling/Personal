namespace Codex.Domain.Apps;

/// <summary>Where a painted clock's dial is, in canvas units: the hands turn about the centre.</summary>
public readonly record struct ClockDial(float CentreX, float CentreY, float Radius);

/// <summary>
/// The painted twin-bell alarm clock on the mantel (Phase 2, release 1, the owner's choice from the
/// mock-up). It is painted with a blank dial; the hands are drawn live over it. The numbers are the
/// painting's own, read back from the file by <c>ShelfArtFilesTests</c>.
/// </summary>
public static class MantelClockArt
{
    public const string Drawable = "mantel_clock";

    public const int PixelWidth = 346;

    public const int PixelHeight = 480;

    /// <summary>The dial's centre across the painting, as a share of its width.</summary>
    public const float DialCentreX = 0.5058f;

    /// <summary>The dial's centre down the painting, as a share of its height.</summary>
    public const float DialCentreY = 0.6f;

    /// <summary>The dial's radius, as a share of the painting's height.</summary>
    public const float DialRadius = 0.2562f;

    public static float Aspect => PixelWidth / (float)PixelHeight;

    /// <summary>The painting inside the clock's slot: its own shape, as tall as fits, centred, its feet on the slot's floor.</summary>
    public static LayoutRect Fit(LayoutRect slot)
    {
        var height = Math.Min(slot.Height, slot.Width / Aspect);
        var width = height * Aspect;
        var centre = (slot.Left + slot.Right) / 2f;
        return new LayoutRect(centre - width / 2f, slot.Bottom - height, centre + width / 2f, slot.Bottom);
    }

    public static ClockDial Dial(LayoutRect art) => new(
        art.Left + art.Width * DialCentreX,
        art.Top + art.Height * DialCentreY,
        art.Height * DialRadius);
}

/// <summary>
/// A painted bronze bookend, cast in one piece with the brace that holds the books: a drawable shipped
/// with Flyleaf, or (<paramref name="OnPhone"/>) a painting made on the phone and kept in its own storage.
/// </summary>
public readonly record struct PaintedBookend(string Drawable, int PixelWidth, int PixelHeight, bool OnPhone = false)
{
    public float Aspect => PixelWidth / (float)PixelHeight;
}

/// <summary>
/// The nine built-in shelves' painted bookends (Phase 2, release 1, the owner's approved mock-up). Each
/// painting is the whole bookend, its brace on the right edge and its plinth along the bottom, so it is
/// drawn at its own shape, the brace's height, and the books lean on it. A shelf the owner added (or any
/// shelf redrawn in Settings) carries one painted on the phone in its glyph (<see cref="PaintedGlyph"/>),
/// and until one lands keeps the drawn wall and statue.
/// </summary>
public static class PaintedBookends
{
    private static readonly IReadOnlyDictionary<string, PaintedBookend> ByGlyph = new Dictionary<string, PaintedBookend>(StringComparer.Ordinal)
    {
        ["folder_finance"] = new("bookend_finance", 333, 420),
        ["folder_travel"] = new("bookend_travel", 385, 420),
        ["folder_shopping"] = new("bookend_shopping", 295, 420),
        ["folder_food"] = new("bookend_food", 242, 420),
        ["folder_health"] = new("bookend_health", 295, 420),
        ["folder_utilities"] = new("bookend_utilities", 321, 420),
        ["folder_productivity"] = new("bookend_productivity", 302, 420),
        ["folder_media"] = new("bookend_media", 340, 420),
        ["folder_smarthome"] = new("bookend_smarthome", 305, 420),
    };

    public static PaintedBookend? For(string? glyph)
    {
        if (PaintedGlyph.Parse(glyph) is { } onPhone)
        {
            return new PaintedBookend(onPhone.File, onPhone.PixelWidth, onPhone.PixelHeight, OnPhone: true);
        }
        return glyph is not null && ByGlyph.TryGetValue(glyph, out var painted) ? painted : null;
    }

    /// <summary>The bookend's width on the shelf: a painting at the brace's height, else the drawn wall and statue.</summary>
    public static float Width(string? glyph, ShelfMetrics metrics) =>
        For(glyph) is { } painted
            ? Height(metrics) * painted.Aspect
            : metrics.BookendWallWidth + metrics.BookendStatueWidth;

    /// <summary>A painted bookend stands as tall as the drawn wall would, so it holds the books up the same way.</summary>
    public static float Height(ShelfMetrics metrics) => metrics.SpineHeight * metrics.BookendWallHeightRatio;
}

/// <summary>
/// A glyph fitted into the statue's place without being squashed: one scale both ways, centred across,
/// its own lowest point on the shelf (a glyph's box usually leaves air under it, which floated the statue).
/// </summary>
public readonly record struct GlyphFit(float Scale, float OffsetX, float OffsetY)
{
    public (float X, float Y) Map(float x, float y) => (OffsetX + x * Scale, OffsetY + y * Scale);

    public static GlyphFit Into(IEnumerable<(float X, float Y)> points, LayoutRect area)
    {
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var (x, y) in points)
        {
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
        if (minX > maxX)
        {
            return new GlyphFit(1f, area.Left, area.Top);
        }

        var width = Math.Max(maxX - minX, 0.0001f);
        var height = Math.Max(maxY - minY, 0.0001f);
        var scale = Math.Min(area.Width / width, area.Height / height);
        var centre = (area.Left + area.Right) / 2f;
        return new GlyphFit(scale, centre - (minX + maxX) / 2f * scale, area.Bottom - maxY * scale);
    }
}
