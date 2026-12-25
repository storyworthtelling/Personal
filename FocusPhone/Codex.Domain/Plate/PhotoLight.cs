namespace Codex.Domain.Plate;

/// <summary>
/// Light's arithmetic (the Plate card's approved board 3) as one 4×5 colour matrix, row by row the way Android's
/// ColorMatrix reads it, so the render folds it into the same single pass as tint and filter.
/// </summary>
public static class PhotoLight
{
    /// <summary>A tenth of a stop a step, so the track's far end is a whole stop either way.</summary>
    public const double StopPerStep = 0.1;

    /// <summary>How much steeper or flatter each contrast step makes the tones.</summary>
    public const double ContrastPerStep = 0.04;

    /// <summary>The tone contrast turns about: middle grey, which stays where it is.</summary>
    public const double MiddleGrey = 128;

    /// <summary>Exposure multiplies every channel; contrast then steepens or flattens about middle grey.</summary>
    public static float[] Matrix(int exposure, int contrast)
    {
        var gain = Math.Pow(2, exposure * StopPerStep);
        var slope = 1 + (contrast * ContrastPerStep);
        var scale = (float)(gain * slope);
        var offset = (float)(MiddleGrey * (1 - slope));
        return
        [
            scale, 0, 0, 0, offset,
            0, scale, 0, 0, offset,
            0, 0, scale, 0, offset,
            0, 0, 0, 1, 0,
        ];
    }

    /// <summary>What the matrix does to one grey value, unclamped; for checking it, not for drawing.</summary>
    public static double Apply(float[] matrix, double value) =>
        (matrix[0] * value) + matrix[4];
}
