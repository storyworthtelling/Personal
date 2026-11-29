namespace Watch.Domain.Wave;

/// <summary>
/// How a track's or an episode's art is shrunk on the phone before it crosses (A55, P14 C2): a square of at most
/// <see cref="Side"/> pixels a side, cut from the middle of the picture, never enlarged, written as a JPEG at the first of
/// <see cref="Qualities"/> that fits <see cref="WaveLimits.ArtBytes"/>, and if none does, each smaller side in turn
/// (<see cref="Sides"/>). Re-encoding leaves the picture's own metadata on the phone. Chosen, not measured: the small
/// square on Now playing is drawn well under this on either watch.
/// </summary>
public static class ArtFit
{
    /// <summary>The most a side may be, in pixels.</summary>
    public const int Side = 192;

    /// <summary>A side smaller than this is not worth sending.</summary>
    public const int SmallestSide = 48;

    /// <summary>The JPEG qualities tried, best first.</summary>
    public static readonly IReadOnlyList<int> Qualities = [80, 70, 60, 50, 40];

    /// <summary>The square cut from a picture of <paramref name="width"/> by <paramref name="height"/>: its left, top and side.</summary>
    public static (int Left, int Top, int Side) Square(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);

        var side = Math.Min(width, height);
        return ((width - side) / 2, (height - side) / 2, side);
    }

    /// <summary>Each side to try in turn: the fitted one (no larger than the square), then half of it while it stays at least <see cref="SmallestSide"/>.</summary>
    public static IReadOnlyList<int> Sides(int square)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(square, 0);

        var side = Math.Min(square, Side);
        var sides = new List<int> { side };
        while (side / 2 >= SmallestSide)
        {
            side /= 2;
            sides.Add(side);
        }
        return sides;
    }

    /// <summary>The largest power of two to decode at that still leaves the square no smaller than its fitted side.</summary>
    public static int SampleFor(int width, int height)
    {
        var (_, _, square) = Square(width, height);
        var fitted = Math.Min(square, Side);
        var sample = 1;
        while (square / (sample * 2) >= fitted)
        {
            sample *= 2;
        }
        return sample;
    }

    /// <summary>Whether a JPEG of <paramref name="length"/> bytes fits one art message.</summary>
    public static bool Fits(int length) => length is > 0 and <= WaveLimits.ArtBytes;
}
