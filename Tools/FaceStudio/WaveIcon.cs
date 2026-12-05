using Watch.Domain.Design;
using Watch.Domain.Kit;

namespace FaceStudio;

/// <summary>
/// Wave's launcher icon (P14 C3; WD §3, family A): one full sine wave, one period, glowing in Wave's glass on a round black
/// icon with a thin rim, as the glyph studies draw it, at every launcher density. Drawn from the kit's own glyph geometry
/// (<see cref="GlyphGeometry"/>), as Dash's is, and at the hour the mockups were drawn at (<see cref="DashIcon.DrawnAt"/>).
/// Committed beside the head and held to this tool by <c>WaveIconTests</c>.
/// </summary>
public static class WaveIcon
{
    public const string Folder = "Watch/Wave.Wear/Resources";

    public static IReadOnlyList<FaceFile> All() =>
        DashIcon.Densities.Select(entry => new FaceFile($"mipmap-{entry.Density}/{DashIcon.Name}.png", Draw(entry.Side).Png())).ToList();

    /// <summary>Wave's glass at the mockups' hour; Wave's glyph takes no lift (<see cref="WatchTokens.GlyphLift"/>).</summary>
    public static Oklch Glass()
    {
        var colour = DayColour.At(WatchApp.Wave, DashIcon.DrawnAt);
        return colour with { L = Math.Clamp(colour.L + WatchTokens.GlyphLift(WatchApp.Wave), 0, 1) };
    }

    public static Raster Draw(int side)
    {
        var raster = new Raster(side, side);
        var centre = side / 2.0;
        raster.Paint((x, y) => Distance(x, y, centre, centre) <= centre, Srgb.Argb(WatchTokens.Ground));

        var rim = WatchTokens.Icon.RimStroke * side;
        raster.Paint((x, y) => Distance(x, y, centre, centre) is var from && from <= centre && from >= centre - rim, Srgb.Argb(WatchTokens.Icon.Rim));

        var glass = Glass();
        var half = GlyphGeometry.WaveStroke * side / 2;
        var glow = GlyphGeometry.Glow * side;
        var points = Sine(side);
        raster.Paint(
            (x, y) => FromWave(x, y, points) is var away && away > half && away < half + glow,
            (x, y) => Srgb.Argb(glass, WatchTokens.Icon.GlowAlpha * Math.Pow(1 - (FromWave(x, y, points) - half) / glow, 2)));
        raster.Paint((x, y) => FromWave(x, y, points) <= half, Srgb.Argb(glass));
        return raster;
    }

    /// <summary>Writes every density under <paramref name="repoRoot"/>'s <see cref="Folder"/> and removes any icon it no longer makes.</summary>
    public static void Write(string repoRoot) => DashIcon.Write(repoRoot, Folder, All());

    // The glyph's sine (mock: glyph("Wave")): WaveSegments straight pieces from WaveFrom to WaveTo, the first crest rising.
    private static (double X, double Y)[] Sine(int side)
    {
        var points = new (double X, double Y)[GlyphGeometry.WaveSegments + 1];
        for (var index = 0; index <= GlyphGeometry.WaveSegments; index++)
        {
            var along = (double)index / GlyphGeometry.WaveSegments;
            var x = side * (GlyphGeometry.WaveFrom + along * (GlyphGeometry.WaveTo - GlyphGeometry.WaveFrom));
            var y = side / 2.0 - Math.Sin(along * 2 * Math.PI) * GlyphGeometry.WaveLift * side;
            points[index] = (x, y);
        }
        return points;
    }

    private static double Distance(double x, double y, double toX, double toY) => Math.Sqrt((x - toX) * (x - toX) + (y - toY) * (y - toY));

    // How far a point is from the sine: the nearest of its pieces, so its round ends come for free.
    private static double FromWave(double x, double y, (double X, double Y)[] points)
    {
        var nearest = double.MaxValue;
        for (var index = 1; index < points.Length; index++)
        {
            var (ax, ay) = points[index - 1];
            var (bx, by) = points[index];
            var dx = bx - ax;
            var dy = by - ay;
            var along = Math.Clamp(((x - ax) * dx + (y - ay) * dy) / (dx * dx + dy * dy), 0, 1);
            nearest = Math.Min(nearest, Distance(x, y, ax + along * dx, ay + along * dy));
        }
        return nearest;
    }
}
