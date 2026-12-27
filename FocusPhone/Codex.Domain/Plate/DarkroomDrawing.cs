namespace Codex.Domain.Plate;

/// <summary>A point of a drawing, in dp from the top left of its box.</summary>
public readonly record struct DrawPoint(float X, float Y);

/// <summary>One crayon stroke: the points it passes through, how wide it is and how much of the ink it lays (0 to 1).</summary>
public sealed record CrayonStroke(IReadOnlyList<DrawPoint> Points, float WidthDp, float Strength);

/// <summary>The safelight by the Darkroom's heading: the lamp and its cord in crayon, and its glass to fill in red.</summary>
public sealed record SafelightDrawing(IReadOnlyList<CrayonStroke> Strokes, IReadOnlyList<DrawPoint> Glass);

/// <summary>
/// The Darkroom's hand-drawn furniture (owner's approval, Dec 2026), drawn in crayon: the developing tray, the line the
/// prints hang from, and the safelight. Drawn by hand, so every stroke wanders a little off true, the same wander every
/// time, never more than <see cref="WanderDp"/>. The views draw these points as they are; the shapes live here.
/// </summary>
public static class DarkroomDrawing
{
    /// <summary>The furthest a stroke wanders from where it belongs.</summary>
    public const float WanderDp = 0.9f;

    /// <summary>The square box the safelight is drawn in.</summary>
    public const float SafelightDp = 34f;

    /// <summary>
    /// The tray, filling a box <paramref name="widthDp"/> by <paramref name="heightDp"/>: its rim, a lighter echo of the
    /// rim where the crayon went round twice, and the well inside.
    /// </summary>
    public static IReadOnlyList<CrayonStroke> Tray(float widthDp, float heightDp) =>
    [
        new(Wander(Rounded(1.5f, 3f, widthDp - 3f, heightDp - 6f, 16f), 1), 3.4f, 1f),
        new(Wander(Rounded(3f, 5f, widthDp - 6f, heightDp - 9f, 15f), 2, 1.3f), 2f, 0.5f),
        new(Wander(Rounded(11f, 13f, widthDp - 22f, heightDp - 26f, 9f), 3), 2.2f, 1f),
    ];

    /// <summary>The line across a page <paramref name="widthDp"/> wide, sagging in the middle, gone over twice.</summary>
    public static IReadOnlyList<CrayonStroke> Cord(float widthDp)
    {
        var sag = 12f * widthDp / 270f;
        IReadOnlyList<DrawPoint> Pass(float drop)
        {
            var steps = Math.Max(2, (int)Math.Ceiling(widthDp / 6f));
            return [.. Enumerable.Range(0, steps + 1).Select(step =>
            {
                var along = step / (float)steps;
                return new DrawPoint(along * widthDp, 6f + drop + (sag * 4f * along * (1f - along)));
            })];
        }

        return
        [
            new(WanderAcross(Pass(0f), 4), 3.2f, 1f),
            new(WanderAcross(Pass(1.4f), 5), 1.8f, 0.45f),
        ];
    }

    /// <summary>The safelight, in a <see cref="SafelightDp"/> box: the cord it hangs from, the lamp, and the glass.</summary>
    public static SafelightDrawing Safelight() => new(
        [
            new(Wander([new(17f, 4f), new(17f, 8f), new(17f, 12f)], 6), 2f, 1f),
            new(Wander([new(8.2f, 12.1f), new(25.8f, 12.1f), new(22.7f, 25.9f), new(11.1f, 25.9f), new(8.2f, 12.1f)], 7), 2.4f, 1f),
        ],
        [new(12f, 15f), new(22f, 15f), new(20f, 24f), new(14f, 24f)]);

    // A rounded rectangle as a closed run of points, each corner ten steps of its arc.
    /// <summary>One wandering line straight across at a height, for how far a book has come.</summary>
    public static CrayonStroke Rule(float toDp, float atDp, float widthDp) =>
        new(WanderAcross(Dense([new(2, atDp), new(Math.Max(3, toDp), atDp)]), 7), widthDp, 1f);

    private static List<DrawPoint> Rounded(float left, float top, float width, float height, float radius)
    {
        var points = new List<DrawPoint>();
        (float X, float Y, float Start)[] corners =
        [
            (left + width - radius, top + radius, -90f),
            (left + width - radius, top + height - radius, 0f),
            (left + radius, top + height - radius, 90f),
            (left + radius, top + radius, 180f),
        ];
        foreach (var (x, y, start) in corners)
        {
            for (var step = 0; step <= 10; step++)
            {
                var angle = (start + (9f * step)) * MathF.PI / 180f;
                points.Add(new DrawPoint(x + (radius * MathF.Cos(angle)), y + (radius * MathF.Sin(angle))));
            }
        }
        points.Add(points[0]);
        return Dense(points);
    }

    // Adds points along each long straight run, so a hand-drawn edge wanders along its length and not only at its ends.
    internal static List<DrawPoint> Dense(List<DrawPoint> points)
    {
        const float step = 8f;
        var dense = new List<DrawPoint> { points[0] };
        for (var i = 1; i < points.Count; i++)
        {
            var (from, to) = (points[i - 1], points[i]);
            var length = MathF.Sqrt(((to.X - from.X) * (to.X - from.X)) + ((to.Y - from.Y) * (to.Y - from.Y)));
            var pieces = Math.Max(1, (int)MathF.Ceiling(length / step));
            for (var piece = 1; piece <= pieces; piece++)
            {
                var along = piece / (float)pieces;
                dense.Add(new DrawPoint(from.X + ((to.X - from.X) * along), from.Y + ((to.Y - from.Y) * along)));
            }
        }
        return dense;
    }

    // Moves each point a little off true, both ways; a closed run stays closed.
    internal static IReadOnlyList<DrawPoint> Wander(IReadOnlyList<DrawPoint> points, uint seed, float reach = 0.8f)
    {
        var noise = new Xorshift(seed);
        var closed = points.Count > 1 && points[0] == points[^1];
        var moved = points.Select(point => new DrawPoint(
            point.X + noise.Within(Math.Min(reach, WanderDp)),
            point.Y + noise.Within(Math.Min(reach, WanderDp)))).ToList();
        if (closed)
        {
            moved[^1] = moved[0];
        }
        return moved;
    }

    // Moves each point up or down only, so a line still starts and ends at the page's edges.
    internal static IReadOnlyList<DrawPoint> WanderAcross(IReadOnlyList<DrawPoint> points, uint seed)
    {
        var noise = new Xorshift(seed);
        return [.. points.Select(point => point with { Y = point.Y + noise.Within(0.8f) })];
    }

    private sealed class Xorshift(uint seed)
    {
        private uint state = seed * 2654435761u | 1u;

        // A value in [-reach, reach].
        public float Within(float reach)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (float)(((state / 4294967296.0) * 2) - 1) * reach;
        }
    }
}
