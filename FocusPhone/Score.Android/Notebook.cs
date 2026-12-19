using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

// System.IO.Path arrives via ImplicitUsings; drawing code means the graphics one.
using Path = Android.Graphics.Path;

namespace Score;

/// <summary>
/// Score paper (the owner's approved mock-up, Dec 2026): the staves ruled down a page, in hairline ink at a light
/// touch, over whatever paper lies behind. Where they fall is <see cref="ScorePaper"/>'s.
/// </summary>
internal sealed class ScorePaperGround(Context context) : Drawable
{
    private readonly Paint line = new(PaintFlags.AntiAlias)
    {
        Color = new Color(Color.ParseColor(DesignTokens.Notebook.StaveInk)) { A = DesignTokens.Notebook.StaveAlpha },
    };

    public override void Draw(Canvas canvas)
    {
        var box = Bounds;
        var density = context.Resources!.DisplayMetrics!.Density;
        line.StrokeWidth = Math.Max(1f, DesignTokens.Shape.HairlineDp * density);
        foreach (var y in ScorePaper.Lines(box.Height(), density))
        {
            canvas.DrawLine(box.Left, box.Top + y, box.Right, box.Top + y, line);
        }
    }

    public override void SetAlpha(int alpha) => line.Alpha = alpha;

    public override void SetColorFilter(ColorFilter? colorFilter) => line.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
    public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
}

/// <summary>
/// A cover taped onto the notebook: the art in its window (§7, never bled to the edge), turned a little by
/// <see cref="Clipping.Tilt"/>, with two strips of gummed tape across opposite corners when it is big enough to
/// need holding down. The tape is drawn after the art, so it lies over the corner as tape does.
/// </summary>
internal sealed class TapedClipping : FrameLayout
{
    private readonly bool taped;
    private readonly Paint tape = new(PaintFlags.AntiAlias)
    {
        Color = new Color(Color.ParseColor(DesignTokens.Notebook.Tape)) { A = DesignTokens.Notebook.TapeAlpha },
    };
    private readonly Paint tapeEdge = new(PaintFlags.AntiAlias)
    {
        Color = new Color(Color.ParseColor(DesignTokens.Notebook.TapeEdge)) { A = DesignTokens.Notebook.TapeEdgeAlpha },
    };
    private readonly Paint shadow = new(PaintFlags.AntiAlias) { Color = new Color(PaperTheme.Ink) { A = 30 } };

    public TapedClipping(Context context, string? key, bool taped) : base(context)
    {
        this.taped = taped;
        Window = new ArtworkWindow(context);
        var inset = Overhang(context);
        SetPadding(inset, inset, inset, inset);
        AddView(Window, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        Rotation = Clipping.Tilt(key);
        SetWillNotDraw(false);
        SetClipChildren(false);
        tapeEdge.SetStyle(Paint.Style.Stroke);
        tapeEdge.StrokeWidth = PaperTheme.Dp(context, DesignTokens.Shape.HairlineDp);
    }

    public ArtworkWindow Window { get; }

    /// <summary>How far the tape (and the shadow) reach past the art, so the clipping's own box holds them.</summary>
    public static int Overhang(Context context) => PaperTheme.Dp(context, DesignTokens.Space.X3);

    protected override void OnDraw(Canvas canvas)
    {
        // A sheet lying on paper casts a shadow down and to the right, a breath away.
        var lift = PaperTheme.Dp(Context!, DesignTokens.Space.X1) / 2f;
        canvas.DrawRect(Window.Left + lift, Window.Top + (lift * 2), Window.Right + lift, Window.Bottom + (lift * 2), shadow);
        base.OnDraw(canvas);
    }

    protected override void DispatchDraw(Canvas canvas)
    {
        base.DispatchDraw(canvas);
        if (!taped)
        {
            return;
        }

        Strip(canvas, Window.Left, Window.Top, -40f);
        Strip(canvas, Window.Right, Window.Bottom, -40f);
    }

    private void Strip(Canvas canvas, float x, float y, float degrees)
    {
        var context = Context!;
        var w = PaperTheme.Dp(context, DesignTokens.Notebook.TapeWidthDp) / 2f;
        var h = PaperTheme.Dp(context, DesignTokens.Notebook.TapeHeightDp) / 2f;
        canvas.Save();
        canvas.Rotate(degrees, x, y);
        var strip = new RectF(x - w, y - h, x + w, y + h);
        canvas.DrawRect(strip, tape);
        canvas.DrawRect(strip, tapeEdge);
        canvas.Restore();
    }
}

/// <summary>
/// The scrubber's track as a pencil line (the approved mock-up): what has played drawn firmly in the tab's hue, what
/// is left dotted in the muted ink. A <see cref="Android.Widget.SeekBar"/>'s progress drawable, read by its level, so
/// the bar stays a slider to TalkBack and a finger.
/// </summary>
internal sealed class PencilTrack(Context context, Color hue) : Drawable
{
    private readonly Paint played = new(PaintFlags.AntiAlias);
    private readonly Paint left = new(PaintFlags.AntiAlias) { Color = PaperTheme.InkMuted };

    public override void Draw(Canvas canvas)
    {
        var box = Bounds;
        var density = context.Resources!.DisplayMetrics!.Density;
        var mid = box.ExactCenterY();
        var at = box.Left + (box.Width() * Level / 10000f);

        MaterialPainters.Pencil(played, hue, density);
        played.SetStyle(Paint.Style.Stroke);
        played.StrokeWidth = 2.4f * density;
        played.StrokeCap = Paint.Cap.Round;

        // A hand-drawn line wanders a little; a ruled one would read as a progress bar.
        var line = new Path();
        line.MoveTo(box.Left, mid);
        line.CubicTo(box.Left + ((at - box.Left) / 3), mid - density, box.Left + ((at - box.Left) * 2 / 3), mid + density, at, mid);
        canvas.DrawPath(line, played);

        left.SetStyle(Paint.Style.Fill);
        var step = 4 * density;
        for (var x = at + step; x < box.Right; x += step)
        {
            canvas.DrawCircle(x, mid, 0.6f * density, left);
        }
    }

    protected override bool OnLevelChange(int level)
    {
        InvalidateSelf();
        return true;
    }

    public override void SetAlpha(int alpha) => played.Alpha = alpha;

    public override void SetColorFilter(ColorFilter? colorFilter) => played.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
    public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
}
