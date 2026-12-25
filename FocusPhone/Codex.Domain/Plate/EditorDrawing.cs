namespace Codex.Domain.Plate;

/// <summary>
/// The editor's hand-drawn marks (the Plate card's approved boards 1 and 2): the straighten ruler in crayon, and the
/// crop frame in grease pencil. Drawn by hand like the Darkroom's furniture, so each stroke wanders a little off true.
/// </summary>
public static class EditorDrawing
{
    /// <summary>The ruler's height in dp: the ticks above its line, the degree labels drawn under it by the view.</summary>
    public const float RulerHeightDp = 34f;

    /// <summary>Where the ruler's line runs, in dp from its top.</summary>
    public const float RulerLineDp = 22f;

    /// <summary>How far in from each end the ruler's first and last tick sit.</summary>
    public const float RulerInsetDp = 8f;

    /// <summary>The length of each corner's bracket along its two edges.</summary>
    public const float BracketDp = 18f;

    /// <summary>Half the length of each edge's handle.</summary>
    public const float HandleDp = 13f;

    /// <summary>The angle at a place along the ruler, 0 its left end and 1 its right, snapped to half degrees.</summary>
    public static double AngleAt(double fraction) =>
        PhotoEdit.None.StraightenTo((Math.Clamp(fraction, 0, 1) * 2 * PhotoEdit.StraightenRange) - PhotoEdit.StraightenRange)
            .Straighten;

    /// <summary>The place along the ruler, 0 to 1, of an angle.</summary>
    public static double PlaceOf(double degrees) =>
        (Math.Clamp(degrees, -PhotoEdit.StraightenRange, PhotoEdit.StraightenRange) + PhotoEdit.StraightenRange)
        / (2.0 * PhotoEdit.StraightenRange);

    /// <summary>The x of a degree mark on a ruler <paramref name="widthDp"/> wide.</summary>
    public static float TickX(float widthDp, double degrees) =>
        RulerInsetDp + ((float)PlaceOf(degrees) * (widthDp - (2 * RulerInsetDp)));

    /// <summary>The ruler: its line gone over twice, then a tick a degree, every fifth longer.</summary>
    public static IReadOnlyList<CrayonStroke> Ruler(float widthDp)
    {
        var line = DarkroomDrawing.Dense([new(RulerInsetDp, RulerLineDp), new(widthDp - RulerInsetDp, RulerLineDp)]);
        var strokes = new List<CrayonStroke>
        {
            new(DarkroomDrawing.WanderAcross(line, 11), 3.2f, 1f),
            new(DarkroomDrawing.WanderAcross(line, 12), 1.6f, 0.45f),
        };
        for (var degree = -PhotoEdit.StraightenRange; degree <= PhotoEdit.StraightenRange; degree++)
        {
            var x = TickX(widthDp, degree);
            var height = degree % 5 == 0 ? 12f : 6f;
            strokes.Add(new([new(x, RulerLineDp), new(x, RulerLineDp - height)], degree % 5 == 0 ? 2.6f : 1.8f, 0.9f));
        }
        return strokes;
    }

    /// <summary>The ruler's pointer at <paramref name="degrees"/>: a stem across the line with a notch at its top.</summary>
    public static IReadOnlyList<CrayonStroke> Pointer(float widthDp, double degrees)
    {
        var x = TickX(widthDp, degrees);
        return
        [
            new([new(x, 1f), new(x, RulerLineDp + 5f)], 3.6f, 1f),
            new([new(x - 5f, 1f), new(x, 7f), new(x + 5f, 1f)], 2.8f, 1f),
        ];
    }

    /// <summary>
    /// The crop frame round a box (in dp within the window): its outline, a bracket at each corner, and a handle across
    /// the middle of each edge, in the order top, bottom, left, right, so the view can draw a held edge in red.
    /// </summary>
    public static IReadOnlyList<CrayonStroke> CropFrame(float left, float top, float right, float bottom)
    {
        var box = DarkroomDrawing.Dense([new(left, top), new(right, top), new(right, bottom), new(left, bottom), new(left, top)]);
        var strokes = new List<CrayonStroke> { new(DarkroomDrawing.Wander(box, 4, 0.6f), 2.4f, 1f) };
        foreach (var (x, y, dx, dy) in new[] { (left, top, 1f, 1f), (right, top, -1f, 1f), (right, bottom, -1f, -1f), (left, bottom, 1f, -1f) })
        {
            strokes.Add(new([new(x, y + (dy * BracketDp)), new(x, y), new(x + (dx * BracketDp), y)], 4.6f, 1f));
        }
        var (midX, midY) = ((left + right) / 2, (top + bottom) / 2);
        strokes.Add(new([new(midX - HandleDp, top), new(midX + HandleDp, top)], 5f, 1f));
        strokes.Add(new([new(midX - HandleDp, bottom), new(midX + HandleDp, bottom)], 5f, 1f));
        strokes.Add(new([new(left, midY - HandleDp), new(left, midY + HandleDp)], 5f, 1f));
        strokes.Add(new([new(right, midY - HandleDp), new(right, midY + HandleDp)], 5f, 1f));
        return strokes;
    }
}
