using Android.Graphics;
using Watch.Domain.Design;
using Watch.Domain.Kit;

namespace Watch.Ui.Wear;

/// <summary>
/// Draws an app's glyph (WD §3, family A), glowing in its colour: Dash's one short horizontal dash with round ends, and
/// Wave's one full sine wave, the first crest rising, and Beat's heartbeat trace (as FaceStudio's icons draw them).
/// </summary>
public static class GlyphPainter
{
    public static void Dash(Canvas canvas, float centreX, float centreY, float side, Oklch colour, double alpha)
    {
        using var paint = WatchPaints.Stroke(colour, (float)(side * GlyphGeometry.DashStroke), alpha, (float)(side * GlyphGeometry.Glow));
        var left = centreX - side / 2;
        canvas.DrawLine(left + (float)(side * GlyphGeometry.DashFrom), centreY, left + (float)(side * GlyphGeometry.DashTo), centreY, paint);
    }

    public static void Wave(Canvas canvas, float centreX, float centreY, float side, Oklch colour, double alpha)
    {
        using var paint = WatchPaints.Stroke(colour, (float)(side * GlyphGeometry.WaveStroke), alpha, (float)(side * GlyphGeometry.Glow));
        using var path = new Android.Graphics.Path();
        var left = centreX - side / 2;
        for (var index = 0; index <= GlyphGeometry.WaveSegments; index++)
        {
            var along = index / (double)GlyphGeometry.WaveSegments;
            var x = left + (float)(side * (GlyphGeometry.WaveFrom + along * (GlyphGeometry.WaveTo - GlyphGeometry.WaveFrom)));
            var y = centreY - (float)(Math.Sin(along * 2 * Math.PI) * GlyphGeometry.WaveLift * side);
            if (index == 0)
            {
                path.MoveTo(x, y);
            }
            else
            {
                path.LineTo(x, y);
            }
        }
        canvas.DrawPath(path, paint);
    }

    public static void Beat(Canvas canvas, float centreX, float centreY, float side, Oklch colour, double alpha)
    {
        using var paint = WatchPaints.Stroke(colour, (float)(side * GlyphGeometry.BeatStroke), alpha, (float)(side * GlyphGeometry.Glow));
        using var path = new Android.Graphics.Path();
        var left = centreX - side / 2;
        var top = centreY - side / 2;
        for (var index = 0; index < GlyphGeometry.BeatTrace.Count; index++)
        {
            var (x, y) = GlyphGeometry.BeatTrace[index];
            if (index == 0)
            {
                path.MoveTo(left + (float)(side * x), top + (float)(side * y));
            }
            else
            {
                path.LineTo(left + (float)(side * x), top + (float)(side * y));
            }
        }
        canvas.DrawPath(path, paint);
    }
}
