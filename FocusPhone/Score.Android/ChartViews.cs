using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

namespace Score;

/// <summary>A sheet pasted on the score paper to hold part of a chart, a hair off square as the boards laid them.</summary>
internal sealed class PastedSheet : LinearLayout
{
    public PastedSheet(Context context, float tilt) : base(context)
    {
        Orientation = Orientation.Vertical;
        Background = PaperUi.Outline(context, PaperTheme.PaperBright, PaperTheme.Hairline, DesignTokens.Shape.RadiusCard);
        var x = PaperTheme.Dp(context, DesignTokens.Space.X3);
        SetPadding(x, x, x, x);
        Elevation = PaperTheme.Dp(context, DesignTokens.Space.X1) / 2f;
        Rotation = tilt;
    }
}

/// <summary>Two octaves of keyboard with a chord's keys filled in.</summary>
internal sealed class KeyboardView : View
{
    public const int WidthDp = 120;
    public const int HeightDp = 44;
    private const float BlackLength = 0.6f;

    private readonly IReadOnlyList<int> held;
    private readonly Paint fill = new(PaintFlags.AntiAlias);
    private readonly Paint line = new(PaintFlags.AntiAlias) { Color = PaperTheme.InkSoft };
    private readonly Color hue;
    private readonly Color cloth;

    public KeyboardView(Context context, IReadOnlyList<int> held, string spoken, BinderArea tab) : base(context)
    {
        this.held = held;
        hue = tab.Hue;
        cloth = tab.Cloth;
        line.SetStyle(Paint.Style.Stroke);
        line.StrokeWidth = PaperTheme.Dp(context, DesignTokens.Shape.HairlineDp);
        ContentDescription = spoken;
    }

    protected override void OnDraw(Canvas canvas)
    {
        foreach (var key in PianoHands.Keyboard)
        {
            var down = held.Contains(key.Pitch);
            fill.Color = key.Black ? down ? hue : PaperTheme.Ink : down ? cloth : PaperTheme.PaperBright;
            var box = new RectF((float)key.Left * Width, 0, (float)(key.Left + key.Width) * Width, key.Black ? Height * BlackLength : Height - line.StrokeWidth);
            canvas.DrawRect(box, fill);
            if (!key.Black)
            {
                canvas.DrawRect(box, line);
            }
        }
    }
}

/// <summary>A guitar chord's diagram: six strings, four frets, a dot for each finger and the fret it starts at when that isn't the nut.</summary>
internal sealed class FretView : View
{
    public const int WidthDp = 74;
    public const int HeightDp = 84;
    private const int FretsShown = 4;

    private readonly GuitarShape shape;
    private readonly float unit;
    private readonly Paint line = new(PaintFlags.AntiAlias) { Color = PaperTheme.InkSoft };
    private readonly Paint nut = new(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };
    private readonly Paint dot = new(PaintFlags.AntiAlias);
    private readonly Paint number = new(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };

    public FretView(Context context, GuitarShape shape, string name, Color hue) : base(context)
    {
        this.shape = shape;
        unit = context.Resources!.DisplayMetrics!.Density;
        line.SetStyle(Paint.Style.Stroke);
        line.StrokeWidth = unit;
        nut.SetStyle(Paint.Style.Stroke);
        nut.StrokeWidth = 3 * unit;
        nut.StrokeCap = Paint.Cap.Round;
        MaterialPainters.Pencil(dot, hue, unit);
        dot.SetStyle(Paint.Style.Fill);
        number.TextSize = PaperTheme.Sp(context, DesignTokens.TypeSp.Label);
        number.SetTypeface(PaperTheme.SansSemibold(context));
        number.TextAlign = Paint.Align.Right;
        ContentDescription = $"{name}. {ChartPages.Spoken(shape)}";
    }

    protected override void OnDraw(Canvas canvas)
    {
        // The board's own drawing, scaled to the view: strings across, frets down, room above for the open rings.
        var scale = Math.Min(Width / (WidthDp * unit), Height / (HeightDp * unit)) * unit;
        var (left, top, across, down) = (13 * scale, 20 * scale, 10.8f * scale, 15 * scale);
        var right = left + (5 * across);
        for (var fret = 1; fret <= FretsShown; fret++)
        {
            canvas.DrawLine(left, top + (fret * down), right, top + (fret * down), line);
        }
        canvas.DrawLine(left, top, right, top, shape.TopFret == 1 ? nut : line);
        if (shape.TopFret > 1)
        {
            canvas.DrawText($"{shape.TopFret}", left - (4 * scale), top + (0.5f * down) + (number.TextSize / 3), number);
        }

        for (var at = 0; at < shape.Frets.Count; at++)
        {
            var x = left + (at * across);
            canvas.DrawLine(x, top, x, top + (FretsShown * down), line);
            var fret = shape.Frets[at];
            if (fret == GuitarShape.Muted)
            {
                var arm = 3 * scale;
                canvas.DrawLine(x - arm, (11 * scale) - arm, x + arm, (11 * scale) + arm, line);
                canvas.DrawLine(x + arm, (11 * scale) - arm, x - arm, (11 * scale) + arm, line);
            }
            else if (fret == 0)
            {
                canvas.DrawCircle(x, 11 * scale, 3 * scale, line);
            }
            else
            {
                canvas.DrawCircle(x, top + ((fret - shape.TopFret + 0.5f) * down), 4.8f * scale, dot);
            }
        }
    }
}

/// <summary>The rules round one bar, with the dotted ring that says Score isn't sure of it.</summary>
internal sealed class BarRules(Context context, bool top, bool right, bool unsure) : Drawable
{
    private readonly Paint rule = new(PaintFlags.AntiAlias) { Color = PaperTheme.Hairline };
    private readonly Paint ring = new(PaintFlags.AntiAlias) { Color = PaperTheme.CautionMark };

    public override void Draw(Canvas canvas)
    {
        var (box, unit) = (Bounds, context.Resources!.DisplayMetrics!.Density);
        rule.StrokeWidth = unit;
        canvas.DrawLine(box.Left, box.Top, box.Left, box.Bottom, rule);
        canvas.DrawLine(box.Left, box.Bottom - (unit / 2), box.Right, box.Bottom - (unit / 2), rule);
        if (top)
        {
            canvas.DrawLine(box.Left, box.Top, box.Right, box.Top, rule);
        }
        if (right)
        {
            canvas.DrawLine(box.Right - (unit / 2), box.Top, box.Right - (unit / 2), box.Bottom, rule);
        }
        if (unsure)
        {
            ring.SetStyle(Paint.Style.Stroke);
            ring.StrokeWidth = 1.6f * unit;
            ring.StrokeCap = Paint.Cap.Round;
            ring.SetPathEffect(new DashPathEffect([0.1f * unit, 3.6f * unit], 0));
            var inset = 5 * unit;
            var corner = PaperTheme.Dp(context, DesignTokens.Shape.RadiusInput);
            canvas.DrawRoundRect(box.Left + inset, box.Top + inset, box.Right - inset, box.Bottom - inset, corner, corner, ring);
        }
    }

    public override void SetAlpha(int alpha) => rule.Alpha = alpha;

    public override void SetColorFilter(ColorFilter? colorFilter) => rule.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
    public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
}

/// <summary>The song's loudness from end to end in pencil strokes.</summary>
internal sealed class LoudnessView : View
{
    public const int HeightDp = 68;

    private readonly IReadOnlyList<float> strokes;
    private readonly Paint pencil = new(PaintFlags.AntiAlias);

    public LoudnessView(Context context, IReadOnlyList<float> strokes, Color hue) : base(context)
    {
        this.strokes = strokes;
        var unit = context.Resources!.DisplayMetrics!.Density;
        MaterialPainters.Pencil(pencil, hue, unit);
        pencil.SetStyle(Paint.Style.Stroke);
        pencil.StrokeWidth = 2.2f * unit;
        pencil.StrokeCap = Paint.Cap.Round;
        ImportantForAccessibility = ImportantForAccessibility.No; // the words beside it say what matters
    }

    protected override void OnDraw(Canvas canvas)
    {
        var step = (float)Width / Math.Max(1, strokes.Count);
        var most = (Height / 2f) - pencil.StrokeWidth;
        for (var at = 0; at < strokes.Count; at++)
        {
            var half = Math.Max(pencil.StrokeWidth, strokes[at] * most);
            canvas.DrawLine((at + 0.5f) * step, (Height / 2f) - half, (at + 0.5f) * step, (Height / 2f) + half, pencil);
        }
    }
}
