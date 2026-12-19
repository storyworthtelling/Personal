using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using Android.Widget;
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
    private readonly bool acrossTheTop;
    private readonly Paint tape = new(PaintFlags.AntiAlias)
    {
        Color = new Color(Color.ParseColor(DesignTokens.Notebook.Tape)) { A = DesignTokens.Notebook.TapeAlpha },
    };
    private readonly Paint tapeEdge = new(PaintFlags.AntiAlias)
    {
        Color = new Color(Color.ParseColor(DesignTokens.Notebook.TapeEdge)) { A = DesignTokens.Notebook.TapeEdgeAlpha },
    };
    private readonly Paint shadow = new(PaintFlags.AntiAlias) { Color = new Color(PaperTheme.Ink) { A = 30 } };

    /// <param name="acrossTheTop">One strip across the top edge, as a clipping pasted into a scrapbook is held
    /// (the Music boards), rather than two across the corners.</param>
    /// <param name="tilt">A turn the page's own layout gave it, in place of the one its key would.</param>
    public TapedClipping(Context context, string? key, bool taped, bool acrossTheTop = false, float? tilt = null)
        : base(context)
    {
        this.taped = taped;
        this.acrossTheTop = acrossTheTop;
        Window = new ArtworkWindow(context);
        var inset = Overhang(context);
        SetPadding(inset, inset, inset, inset);
        AddView(Window, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        Rotation = tilt ?? Clipping.Tilt(key);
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

        if (acrossTheTop)
        {
            Strip(canvas, (Window.Left + Window.Right) / 2f, Window.Top, -3f);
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
/// A show's logo as a sticker (the approved Podcasts board): the art with a border of bright paper cut round it,
/// pressed on at a turn and lifted a breath off the page, so it reads as stuck on rather than taped in.
/// </summary>
internal sealed class Sticker : FrameLayout
{
    public Sticker(Context context, float tilt) : base(context)
    {
        var edge = PaperTheme.Dp(context, DesignTokens.Space.X1);
        var backing = new GradientDrawable();
        backing.SetColor(PaperTheme.PaperBright);
        backing.SetCornerRadius(PaperTheme.Dp(context, DesignTokens.Shape.RadiusCard));
        Background = backing;
        SetPadding(edge, edge, edge, edge);
        Elevation = edge / 2f;
        Rotation = tilt;
        Window = new ArtworkWindow(context);
        AddView(Window, new LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
    }

    public ArtworkWindow Window { get; }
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

/// <summary>
/// A clipping's name on a slip of paper pasted over its foot (the Music boards): the name in the Serif, what it
/// counts beside it in the soft ink.
/// </summary>
internal static class PaperSlip
{
    public static View For(Context context, string name, string? count)
    {
        var slip = new LinearLayout(context) { Orientation = Orientation.Horizontal };
        slip.SetGravity(GravityFlags.Bottom);
        var x = PaperTheme.Dp(context, DesignTokens.Space.X2);
        var y = PaperTheme.Dp(context, DesignTokens.Space.X1);
        slip.SetPadding(x, y, x, y);
        slip.SetBackgroundColor(PaperTheme.PaperBright);
        slip.Elevation = PaperTheme.Dp(context, DesignTokens.Space.X1) / 2f;

        var label = PaperUi.Heading(context, name);
        label.AccessibilityHeading = false; // a label on a picture, not a heading of the page
        slip.AddView(label);
        if (!string.IsNullOrEmpty(count))
        {
            var number = PaperUi.Label(context, count);
            number.SetPadding(PaperTheme.Dp(context, DesignTokens.Space.X1), 0, 0, 0);
            slip.AddView(number);
        }

        return slip;
    }
}

/// <summary>
/// A page whose clippings lie where its board laid them, scaled to the page's width: each child is placed by a rule
/// in dp of that width (<see cref="ClippingPlace"/>), and the page is as tall as its own rule says. A child placed
/// with no size (a paper slip) takes its own.
/// </summary>
internal sealed class ClippingPage(Context context, Func<float, float> heightDp) : ViewGroup(context)
{
    private readonly List<(View View, Func<float, ClippingPlace> Place)> placed = [];

    /// <summary>Lays <paramref name="view"/> at its place; a clipping's own overhang (tape, shadow) reaches past it.</summary>
    public void Add(View view, Func<float, ClippingPlace> place, int overhangPx = 0)
    {
        placed.Add((view, width =>
        {
            var at = place(width);
            var reach = overhangPx / Density;
            return at with
            {
                LeftDp = at.LeftDp - reach,
                TopDp = at.TopDp - reach,
                WidthDp = float.IsNaN(at.WidthDp) ? at.WidthDp : at.WidthDp + (2 * reach),
                HeightDp = float.IsNaN(at.HeightDp) ? at.HeightDp : at.HeightDp + (2 * reach),
            };
        }));
        AddView(view);
    }

    private float Density => Context!.Resources!.DisplayMetrics!.Density;

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        var widthDp = width / Density;
        foreach (var (view, place) in placed)
        {
            var at = place(widthDp);
            view.Measure(Spec(at.WidthDp), Spec(at.HeightDp));
        }

        SetMeasuredDimension(width, (int)Math.Ceiling(heightDp(widthDp) * Density));
    }

    protected override void OnLayout(bool changed, int l, int t, int r, int b)
    {
        var widthDp = (r - l) / Density;
        foreach (var (view, place) in placed)
        {
            var at = place(widthDp);
            var left = (int)(at.LeftDp * Density);
            var top = (int)(at.TopDp * Density);
            view.Layout(left, top, left + view.MeasuredWidth, top + view.MeasuredHeight);
        }
    }

    private int Spec(float dp) => float.IsNaN(dp)
        ? MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified)
        : MeasureSpec.MakeMeasureSpec((int)(dp * Density), MeasureSpecMode.Exactly);
}
