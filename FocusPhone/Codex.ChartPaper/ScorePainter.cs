using Codex.Domain.Charts;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;

namespace Codex.ChartPaper;

/// <summary>Draws the lines <see cref="ScoreEngraver"/> lays out, a space of the staff at a time.</summary>
/// <param name="space">The space between two staff lines, in points.</param>
internal sealed class ScorePainter(float space)
{
    public float Space => space;

    public double Measure(string text, ScoreLettering kind) => ChartLettering.Measure(text, Font(kind)) / space;

    public static float Height(ScoreSystem system, float space) => (float)(system.Height * system.Scale) * space;

    public void Draw(SKCanvas canvas, ScoreSystem system, float left, float top)
    {
        canvas.Save();
        canvas.Translate(left, top);
        canvas.Scale((float)system.Scale);
        foreach (var word in system.Words)
        {
            ChartLettering.Draw(canvas, word.Text, (float)word.X * space, (float)word.Y * space, Font(word.Kind),
                word.Kind is ScoreLettering.BarNumber or ScoreLettering.NotHeard ? SheetFrame.InkSoft : SheetFrame.Ink);
        }

        canvas.Scale(space);
        using var line = new SKPaint { Color = SheetFrame.Ink, IsAntialias = true, IsStroke = true };
        using var fill = new SKPaint { Color = SheetFrame.Ink, IsAntialias = true };
        foreach (var drawn in system.Lines)
        {
            line.StrokeWidth = (float)drawn.Thickness;
            canvas.DrawLine((float)drawn.X1, (float)drawn.Y1, (float)drawn.X2, (float)drawn.Y2, line);
        }
        foreach (var sign in system.Signs)
        {
            MusicOutline.Draw(canvas, sign.Sign, (float)sign.X, (float)sign.Y, 1, fill);
        }
        foreach (var beam in system.Beams)
        {
            using var shape = new SKPath();
            shape.AddPoly(
            [
                new((float)beam.X1, (float)beam.Y1), new((float)beam.X2, (float)beam.Y2),
                new((float)beam.X2, (float)(beam.Y2 + beam.Depth)), new((float)beam.X1, (float)(beam.Y1 + beam.Depth)),
            ]);
            canvas.DrawPath(shape, fill);
        }
        foreach (var tie in system.Ties)
        {
            var (outer, inner) = tie.Bow;
            var quarter = (tie.X2 - tie.X1) / 4;
            using var shape = new SKPath();
            shape.MoveTo((float)tie.X1, (float)tie.Y);
            shape.CubicTo((float)(tie.X1 + quarter), (float)outer, (float)(tie.X2 - quarter), (float)outer, (float)tie.X2, (float)tie.Y);
            shape.CubicTo((float)(tie.X2 - quarter), (float)inner, (float)(tie.X1 + quarter), (float)inner, (float)tie.X1, (float)tie.Y);
            shape.Close();
            canvas.DrawPath(shape, fill);
        }
        canvas.Restore();
    }

    // Sized by the staff, and never above the page's own body.
    private SKFont Font(ScoreLettering kind) => fonts[(int)kind] ??= SheetFrame.Sans(Math.Min(PaperTypeScale.Body, (float)ScoreEngraver.Size(kind) * space));

    private readonly SKFont?[] fonts = new SKFont?[Enum.GetValues<ScoreLettering>().Length];
}
