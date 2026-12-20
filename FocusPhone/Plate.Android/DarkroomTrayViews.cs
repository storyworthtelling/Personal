using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Widget;
using Codex.Domain.Plate;
using Codex.Ui;
using Storyworthtelling.Materials.Android;
using Path = Android.Graphics.Path;

namespace Plate;

/// <summary>
/// Draws <see cref="DarkroomDrawing"/>'s strokes in wax crayon (DESIGN.md §2; owner's approval of the developing tray,
/// Dec 2026). Every view below is decoration: what it holds says itself aloud.
/// </summary>
internal static class CrayonInk
{
    public static void Strokes(Canvas canvas, IReadOnlyList<CrayonStroke> strokes, Color ink, float density, Paint paint)
    {
        MaterialPainters.Crayon(paint, ink, density);
        paint.SetStyle(Paint.Style.Stroke);
        paint.StrokeCap = Paint.Cap.Round;
        paint.StrokeJoin = Paint.Join.Round;
        foreach (var stroke in strokes)
        {
            paint.StrokeWidth = stroke.WidthDp * density;
            paint.Alpha = (int)Math.Round(255 * stroke.Strength);
            canvas.DrawPath(PathOf(stroke.Points, density, close: false), paint);
        }
    }

    public static void Fill(Canvas canvas, IReadOnlyList<DrawPoint> points, Color ink, float density, Paint paint)
    {
        MaterialPainters.Crayon(paint, ink, density);
        paint.SetStyle(Paint.Style.Fill);
        canvas.DrawPath(PathOf(points, density, close: true), paint);
    }

    private static Path PathOf(IReadOnlyList<DrawPoint> points, float density, bool close)
    {
        var path = new Path();
        path.MoveTo(points[0].X * density, points[0].Y * density);
        for (var i = 1; i < points.Count; i++)
        {
            path.LineTo(points[i].X * density, points[i].Y * density);
        }
        if (close)
        {
            path.Close();
        }
        return path;
    }
}

/// <summary>The developing tray: its rim, the rim's echo and its well in crayon, round the one print lying in it.</summary>
internal sealed class TrayView : FrameLayout
{
    private readonly Paint paint = new();
    private readonly float density;

    public TrayView(Context context) : base(context)
    {
        density = context.Resources!.DisplayMetrics!.Density;
        SetWillNotDraw(false);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        CrayonInk.Strokes(canvas, DarkroomDrawing.Tray(Width / density, Height / density), PaperTheme.Ink, density, paint);
    }
}

/// <summary>The line the prints hang from, sagging across the page, gone over twice in crayon.</summary>
internal sealed class CordView : View
{
    private readonly Paint paint = new();
    private readonly float density;

    public CordView(Context context) : base(context)
    {
        density = context.Resources!.DisplayMetrics!.Density;
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        CrayonInk.Strokes(canvas, DarkroomDrawing.Cord(Width / density), PaperTheme.Ink, density, paint);
    }
}

/// <summary>A peg on the line, crayoned: a little block of wood and its spring.</summary>
internal sealed class PegView : View
{
    private readonly Paint paint = new();
    private readonly float density;

    public PegView(Context context) : base(context)
    {
        density = context.Resources!.DisplayMetrics!.Density;
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var (width, height) = (Width / density, Height / density);
        var inset = width / 4f;
        IReadOnlyList<DrawPoint> block = [new(inset, 0f), new(width - inset, 0f), new(width - inset, height), new(inset, height), new(inset, 0f)];
        CrayonInk.Fill(canvas, block, PaperTheme.PaperShade, density, paint);
        CrayonInk.Strokes(canvas,
            [new CrayonStroke(block, 1.8f, 1f), new CrayonStroke([new(width / 2f, height / 6f), new(width / 2f, height * 0.7f)], 1.2f, 1f)],
            PaperTheme.Ink, density, paint);
    }
}

/// <summary>The safelight by the Darkroom's heading: the lamp on its cord in crayon, its glass in red crayon.</summary>
internal sealed class SafelightView : View
{
    private readonly Paint paint = new();
    private readonly float density;

    public SafelightView(Context context) : base(context)
    {
        density = context.Resources!.DisplayMetrics!.Density;
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var scale = Math.Min(Width, Height) / (DarkroomDrawing.SafelightDp * density);
        var save = canvas.Save();
        canvas.Scale(scale, scale);
        var safelight = DarkroomDrawing.Safelight();
        CrayonInk.Fill(canvas, safelight.Glass, PaperTheme.ProblemMark, density, paint);
        CrayonInk.Strokes(canvas, safelight.Strokes, PaperTheme.Ink, density, paint);
        canvas.RestoreToCount(save);
    }
}
