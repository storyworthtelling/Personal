using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Views;
using Android.Views.Animations;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

namespace Post;

/// <summary>
/// Filing as a paper airplane, drawn over the whole window so the plane can reach the binder tab (Phase 2 design, the
/// owner's approved mock-up): the Filed stamp lands on the bundle, the bundle folds into a plane and flies in an arc
/// into the Filed tab; <see cref="Undo"/> flies it back and unfolds it; <see cref="Lift"/> takes a deleted bundle off
/// the page with no plane. The beats and the path are <see cref="FilingFlight"/>'s and <see cref="PaperPlane"/>'s;
/// this only paints them. With animations turned off nothing is drawn and the screen simply changes. Decorative: the
/// dog-ear says what happened.
/// </summary>
internal sealed class PaperFlight : View
{
    private readonly Bitmap bundle;
    private readonly Bitmap stamp;
    private readonly RectF home;
    private readonly FlightPoint tab;
    private readonly View source;
    private readonly Paint bitmapPaint = new() { FilterBitmap = true, AntiAlias = true };
    private readonly Paint paper = new() { AntiAlias = true, Color = MailboxDesk.Card };
    private readonly Paint pencil = new();
    private readonly Android.Graphics.Path outline = new();
    private ViewGroup? layer;
    private FlightPhase phase;
    private float progress;
    private Animator? running;
    private bool released;

    private PaperFlight(Context context, Bitmap bundle, Bitmap stamp, RectF home, FlightPoint tab, View source)
        : base(context)
    {
        this.bundle = bundle;
        this.stamp = stamp;
        this.home = home;
        this.tab = tab;
        this.source = source;
        ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants;
        var perDp = context.Resources!.DisplayMetrics!.Density;
        MaterialPainters.Pencil(pencil, PaperTheme.InkMuted, perDp);
        pencil.SetStyle(Paint.Style.Stroke);
        pencil.StrokeWidth = DesignTokens.Shape.HairlineDp * 2 * perDp;
    }

    /// <summary>
    /// Takes a picture of <paramref name="bundleView"/> and its stamp, ready to fly to <paramref name="filedTab"/>;
    /// null when animations are off or either view isn't on the screen.
    /// </summary>
    public static PaperFlight? Capture(Activity host, View bundleView, View? filedTab, string stampWords)
    {
        if (PaperMotion.Reduced || filedTab is null || !Laid(bundleView) || !Laid(filedTab))
        {
            return null;
        }

        return new PaperFlight(host, Picture(bundleView), Picture(StampView(host, stampWords)),
            InWindow(bundleView), Centre(InWindow(filedTab)), bundleView);
    }

    /// <summary>Stamps, folds and flies the bundle into the Filed tab.</summary>
    public void File() => Run(FlightKind.File, then: Detach);

    /// <summary>
    /// Flies the plane back from the tab and unfolds it where the bundle lay, then lets go of the pictures and calls
    /// <paramref name="landed"/>, which puts the bundle itself back.
    /// </summary>
    public void Undo(Action landed)
    {
        if (released)
        {
            landed();
            return;
        }

        Run(FlightKind.Undo, then: () =>
        {
            Release();
            landed();
        });
    }

    /// <summary>Lets go of the pictures once the filing can no longer be taken back. Safe to call twice.</summary>
    public void Release()
    {
        if (released)
        {
            return;
        }

        released = true;
        running?.Cancel();
        Detach();
        bundle.Recycle();
        stamp.Recycle();
    }

    /// <summary>Lifts a deleted bundle off the page, with no plane.</summary>
    public static void Lift(Activity host, View bundleView)
    {
        if (PaperMotion.Reduced || !Laid(bundleView))
        {
            return;
        }

        var flight = new PaperFlight(host, Picture(bundleView), Bitmap.CreateBitmap(1, 1, Bitmap.Config.Argb8888!)!,
            InWindow(bundleView), new FlightPoint(0, 0), bundleView);
        flight.Run(FlightKind.Delete, then: flight.Release);
    }

    private void Run(FlightKind kind, Action then)
    {
        running?.Cancel();
        if (Context is not Activity host || host.Window?.DecorView is not ViewGroup decor)
        {
            then();
            return;
        }

        if (layer is null)
        {
            decor.AddView(this, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            layer = decor;
        }

        // The bundle's own row is replaced by the picture of it while the picture moves.
        source.Alpha = 0f;
        var beats = new List<Animator>();
        foreach (var step in FilingFlight.Steps(kind))
        {
            var beat = ValueAnimator.OfFloat(0f, 1f)!;
            beat.SetDuration(step.DurationMs);
            beat.SetInterpolator(new DecelerateInterpolator());
            var stepPhase = step.Phase;
            beat.Update += (_, e) =>
            {
                phase = stepPhase;
                progress = (float)e.Animation.AnimatedValue!;
                Invalidate();
            };
            beats.Add(beat);
        }

        var set = new AnimatorSet();
        set.PlaySequentially([.. beats]);
        var cancelled = false;
        set.AnimationCancel += (_, _) => cancelled = true;
        set.AnimationEnd += (_, _) =>
        {
            // A reload has replaced the row by now; a row still there, as after an undo, shows again.
            source.Alpha = 1f;
            if (!cancelled)
            {
                then();
            }
        };
        running = set;
        set.Start();
    }

    private void Detach()
    {
        if (layer is not null)
        {
            layer.RemoveView(this);
            layer = null;
        }
        source.Alpha = 1f;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        switch (phase)
        {
            case FlightPhase.Stamp:
                canvas.DrawBitmap(bundle, null, home, bitmapPaint);
                DrawStamp(canvas, StampPlace(home), 1.5f - 0.5f * progress, progress);
                break;
            case FlightPhase.Fold:
                DrawFolding(canvas, Centre(home), progress, 1f, 0f);
                break;
            case FlightPhase.Unfold:
                DrawFolding(canvas, Centre(home), 1f - progress, 1f, 0f);
                break;
            case FlightPhase.Fly:
                DrawFlying(canvas, Centre(home), tab, progress, fadeOut: true);
                break;
            case FlightPhase.FlyBack:
                DrawFlying(canvas, tab, Centre(home), progress, fadeOut: false);
                break;
            case FlightPhase.Lift:
                bitmapPaint.Alpha = (int)(255 * (1f - progress));
                var lifted = new RectF(home);
                lifted.Offset(0, -progress * home.Height() / 2);
                canvas.DrawBitmap(bundle, null, lifted, bitmapPaint);
                bitmapPaint.Alpha = 255;
                break;
        }
    }

    // The plane on its arc: shrinking as it nears the tab, and gone into it over the last fifth.
    private void DrawFlying(Canvas canvas, FlightPoint from, FlightPoint to, float t, bool fadeOut)
    {
        var at = FilingFlight.Arc(from, to, t);
        var heading = FilingFlight.Heading(from, to, t);
        var nearTab = fadeOut ? t : 1f - t;
        var alpha = nearTab > 0.8f ? (1f - nearTab) / 0.2f : 1f;
        canvas.Save();
        canvas.Rotate(heading - NoseHeading(), at.X, at.Y);
        DrawFolding(canvas, at, 1f, 1f - 0.5f * nearTab, 1f - alpha);
        canvas.Restore();
    }

    // The paper part-way between the bundle (0) and the plane (1), centred on at: the picture of the bundle showing
    // through as it folds, the paper's own face as it closes, the crease, and the stamp riding on the wing.
    private void DrawFolding(Canvas canvas, FlightPoint at, float folded, float scale, float faded)
    {
        var flat = PlaneBox(home, at, 0f, 1f);
        var box = PlaneBox(home, at, folded, scale);
        var points = PaperPlane.Outline(folded);
        outline.Reset();
        outline.MoveTo(Map(points[0], box).X, Map(points[0], box).Y);
        foreach (var point in points.Skip(1))
        {
            var mapped = Map(point, box);
            outline.LineTo(mapped.X, mapped.Y);
        }
        outline.Close();

        var opacity = (int)(255 * (1f - faded));
        canvas.Save();
        canvas.ClipPath(outline);
        paper.Alpha = opacity;
        canvas.DrawPath(outline, paper);
        bitmapPaint.Alpha = (int)(opacity * (1f - folded));
        canvas.DrawBitmap(bundle, null, folded == 0f ? flat : box, bitmapPaint);
        bitmapPaint.Alpha = 255;
        canvas.Restore();

        pencil.Alpha = opacity;
        canvas.DrawPath(outline, pencil);
        var (creaseFrom, creaseTo) = PaperPlane.Crease(folded);
        var a = Map(creaseFrom, box);
        var b = Map(creaseTo, box);
        canvas.DrawLine(a.X, a.Y, b.X, b.Y, pencil);

        var wing = Map(new FlightPoint(0.5f, 0.45f), box);
        var stampScale = (box.Width() * (0.45f + 0.55f * (1f - folded))) / Math.Max(1, stamp.Width);
        DrawStamp(canvas, Between(StampPlace(flat), wing, folded), Math.Min(1f, stampScale), 1f - faded);
    }

    private void DrawStamp(Canvas canvas, FlightPoint centre, float scale, float alpha)
    {
        var width = stamp.Width * scale;
        var height = stamp.Height * scale;
        canvas.Save();
        canvas.Rotate(DesignTokens.Stationery.FiledStampTurnDegrees, centre.X, centre.Y);
        bitmapPaint.Alpha = (int)(255 * Math.Clamp(alpha, 0f, 1f));
        canvas.DrawBitmap(stamp, null,
            new RectF(centre.X - width / 2, centre.Y - height / 2, centre.X + width / 2, centre.Y + height / 2), bitmapPaint);
        bitmapPaint.Alpha = 255;
        canvas.Restore();
    }

    // The box the paper fills: the bundle's own size flat, a plane's size folded (about a third of the bundle's width,
    // never wider than the binder gutter's tab), centred on at.
    private RectF PlaneBox(RectF bundleBox, FlightPoint at, float folded, float scale)
    {
        var planeWidth = Math.Min(bundleBox.Width() / 3, PaperTheme.Dp(Context!, BinderTabs.WidthDp) * 1.2f);
        var planeHeight = planeWidth * 0.6f;
        var width = (bundleBox.Width() + (planeWidth - bundleBox.Width()) * folded) * scale;
        var height = (bundleBox.Height() + (planeHeight - bundleBox.Height()) * folded) * scale;
        return new RectF(at.X - width / 2, at.Y - height / 2, at.X + width / 2, at.Y + height / 2);
    }

    // Which way the folded plane's nose points in its own box, so the flight can turn it to the arc's heading.
    private float NoseHeading()
    {
        var box = PlaneBox(home, new FlightPoint(0, 0), 1f, 1f);
        var tail = Map(PaperPlane.Folded[0], box);
        var nose = Map(PaperPlane.Folded[1], box);
        return (float)(Math.Atan2(nose.Y - tail.Y, nose.X - tail.X) * 180 / Math.PI);
    }

    // The stamp lands on the top piece, a little right of the bundle's middle.
    private static FlightPoint StampPlace(RectF box) => new(box.Left + box.Width() * 0.55f, box.Top + box.Height() * 0.6f);

    private static FlightPoint Map(FlightPoint unit, RectF box) =>
        new(box.Left + unit.X * box.Width(), box.Top + unit.Y * box.Height());

    private static FlightPoint Between(FlightPoint a, FlightPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static FlightPoint Centre(RectF box) => new(box.CenterX(), box.CenterY());

    private static bool Laid(View view) => view.IsAttachedToWindow && view.Width > 0 && view.Height > 0;

    private static RectF InWindow(View view)
    {
        var at = new int[2];
        view.GetLocationInWindow(at);
        return new RectF(at[0], at[1], at[0] + view.Width, at[1] + view.Height);
    }

    private static Bitmap Picture(View view)
    {
        var picture = Bitmap.CreateBitmap(view.Width, view.Height, Bitmap.Config.Argb8888!)!;
        view.Draw(new Canvas(picture));
        return picture;
    }

    private static View StampView(Context context, string words)
    {
        var view = FiledDesk.Stamp(context, words);
        view.Rotation = 0f;
        view.Measure(
            MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified),
            MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
        view.Layout(0, 0, view.MeasuredWidth, view.MeasuredHeight);
        return view;
    }
}
