namespace Codex.Domain.Plate;

/// <summary>
/// The grease pencil on a burst (the approved boards 7 and 8): a ring round each face Plate picked, a box round each
/// ringed frame on the contact strip, and a cross over each it passed over. Drawn by hand, the same wander every time.
/// </summary>
public static class BurstDrawing
{
    /// <summary>
    /// A ring round a face lying in <paramref name="box"/> on a picture drawn <paramref name="widthDp"/> by
    /// <paramref name="heightDp"/>, a little wider than the face, overshooting where it closes as a hand does.
    /// </summary>
    public static IReadOnlyList<CrayonStroke> Ring(FaceBox box, float widthDp, float heightDp, uint seed)
    {
        var cx = (box.Left + (box.Width / 2)) * widthDp;
        var cy = (box.Top + (box.Height / 2)) * heightDp;
        var rx = Math.Max(8f, box.Width * widthDp * 0.62f);
        var ry = Math.Max(8f, box.Height * heightDp * 0.66f);
        var points = Enumerable.Range(0, 27)
            .Select(step => step * 2f * MathF.PI / 24f)
            .Select(angle => new DrawPoint(cx + (rx * MathF.Cos(angle)), cy + (ry * MathF.Sin(angle))))
            .ToList();
        return [new(DarkroomDrawing.Wander(points, seed, 0.9f), 2.6f, 1f)];
    }

    /// <summary>The box round a ringed frame on the strip, <paramref name="sideDp"/> square.</summary>
    public static IReadOnlyList<CrayonStroke> Picked(float sideDp, uint seed)
    {
        var inset = 2f;
        var box = DarkroomDrawing.Dense([new(inset, inset), new(sideDp - inset, inset), new(sideDp - inset, sideDp - inset),
            new(inset, sideDp - inset), new(inset, inset)]);
        return [new(DarkroomDrawing.Wander(box, seed, 0.8f), 2.6f, 1f)];
    }

    /// <summary>The cross over a frame passed over, <paramref name="sideDp"/> square.</summary>
    public static IReadOnlyList<CrayonStroke> Cross(float sideDp, uint seed)
    {
        var (near, far) = (sideDp * 0.23f, sideDp * 0.77f);
        return
        [
            new(DarkroomDrawing.Wander(DarkroomDrawing.Dense([new(near, near), new(far, far)]), seed, 0.8f), 2.4f, 0.9f),
            new(DarkroomDrawing.Wander(DarkroomDrawing.Dense([new(far, near), new(near, far)]), seed + 1, 0.8f), 2.4f, 0.9f),
        ];
    }
}
