using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Ui;
using Storyworthtelling.Materials.Android;

namespace Plate;

/// <summary>
/// The straighten ruler (the Plate card's approved board 2): a crayoned line from 15° left to 15° right, a tick a
/// degree, and a pointer in Plate's colour. Dragging turns the picture; a tap puts it back to level. To TalkBack it is
/// a slider read in words, stepping a half degree at a time.
/// </summary>
internal sealed class StraightenRulerView : View, IDrawnControls
{
    private const float LabelGapDp = 4f;

    private readonly Action<double, bool> onChanged;
    private readonly Paint crayon = new() { AntiAlias = true };
    private readonly Paint label = new(PaintFlags.AntiAlias);
    private readonly float density;
    private double angle;
    private float downX;
    private bool moved;

    /// <param name="onChanged">Called with the angle as it moves (false) and once a finger lifts (true).</param>
    public StraightenRulerView(Context context, Action<double, bool> onChanged) : base(context)
    {
        this.onChanged = onChanged;
        density = context.Resources!.DisplayMetrics!.Density;
        label.Color = PaperTheme.InkSoft;
        label.TextSize = PaperTheme.Sp(context, DesignTokens.TypeSp.Label);
        label.TextAlign = Paint.Align.Center;
        label.SetTypeface(PaperTheme.SansRegular(context));
        Focusable = true;
        ImportantForAccessibility = ImportantForAccessibility.Yes;
        Describe();
    }

    /// <summary>The whole ruler answers a touch: a drag anywhere along it turns the picture, a tap levels it.</summary>
    public bool HasControlAt(float x, float y) => true;

    public void Show(double degrees)
    {
        angle = degrees;
        Describe();
        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var height = (int)Math.Ceiling((EditorDrawing.RulerHeightDp + LabelGapDp) * density + label.TextSize);
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), height);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var widthDp = Width / density;
        CrayonInk.Strokes(canvas, EditorDrawing.Ruler(widthDp), PaperTheme.Ink, density, crayon);
        var baseline = (EditorDrawing.RulerHeightDp + LabelGapDp) * density + label.TextSize * 0.8f;
        for (var degree = -PhotoEdit.StraightenRange; degree <= PhotoEdit.StraightenRange; degree += 5)
        {
            // Not copy: a scale's own numbers, like a ruler's inches.
            canvas.DrawText(degree.ToString(System.Globalization.CultureInfo.InvariantCulture),
                EditorDrawing.TickX(widthDp, degree) * density, baseline, label);
        }
        CrayonInk.Strokes(canvas, EditorDrawing.Pointer(widthDp, angle), PaperTheme.PlateMark, density, crayon);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || Width <= 0)
        {
            return false;
        }

        var inset = EditorDrawing.RulerInsetDp * density;
        var fraction = (e.GetX() - inset) / Math.Max(1f, Width - (2 * inset));
        switch (e.Action)
        {
            case MotionEventActions.Down:
                downX = e.GetX();
                moved = false;
                Parent?.RequestDisallowInterceptTouchEvent(true);
                return true;
            case MotionEventActions.Move:
                if (!moved && Math.Abs(e.GetX() - downX) < ViewConfiguration.Get(Context)!.ScaledTouchSlop)
                {
                    return true;
                }
                moved = true;
                Change(EditorDrawing.AngleAt(fraction), false);
                return true;
            case MotionEventActions.Up:
                Parent?.RequestDisallowInterceptTouchEvent(false);
                // A tap, not a drag, puts it back to level (approved board 2).
                Change(moved ? EditorDrawing.AngleAt(fraction) : 0, true);
                return true;
            case MotionEventActions.Cancel:
                Parent?.RequestDisallowInterceptTouchEvent(false);
                Change(angle, true);
                return true;
            default:
                return base.OnTouchEvent(e);
        }
    }

    public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
    {
        base.OnInitializeAccessibilityNodeInfo(info);
        if (info is null)
        {
            return;
        }
        info.ClassName = "android.widget.SeekBar"; // not copy: the class TalkBack reads a slider by
        info.SetRangeInfo(new AccessibilityNodeInfo.RangeInfo(
            (int)RangeType.Float, -PhotoEdit.StraightenRange, PhotoEdit.StraightenRange, (float)angle));
        info.StateDescription = EditWords.Straighten(angle);
        info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollForward);
        info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollBackward);
    }

    public override bool PerformAccessibilityAction(Android.Views.Accessibility.Action action, Bundle? arguments)
    {
        switch (action)
        {
            case Android.Views.Accessibility.Action.ScrollForward:
                Change(angle + 0.5, true);
                return true;
            case Android.Views.Accessibility.Action.ScrollBackward:
                Change(angle - 0.5, true);
                return true;
            default:
                return base.PerformAccessibilityAction(action, arguments);
        }
    }

    private void Change(double degrees, bool final)
    {
        var snapped = PhotoEdit.None.StraightenTo(degrees).Straighten;
        var changed = snapped != angle;
        angle = snapped;
        Describe();
        Invalidate();
        if (changed || final)
        {
            onChanged(angle, final);
        }
    }

    private void Describe()
    {
        ContentDescription = "Straighten";
        StateDescription = EditWords.Straighten(angle);
    }
}

/// <summary>
/// One of Light's and Colour's pencil tracks (approved boards 3 and 4): the middle mark is as taken, a pencil line runs
/// from it to the thumb, and the rest is a dotted line. A SeekBar underneath, so TalkBack reads and moves it as one,
/// its state said in words.
/// </summary>
internal sealed class EditTrack : SeekBar
{
    private readonly int steps;
    private readonly Func<int, string> words;
    private int value;

    public EditTrack(Context context, string name, int steps, Func<int, string> words, Action<int, bool> onChanged)
        : base(context)
    {
        this.steps = steps;
        this.words = words;
        Max = 2 * steps;
        Progress = steps;
        ProgressDrawable = new CentredPencil(context);
        SetThumb(new PencilKnob(context));
        SplitTrack = false;
        Background = null;
        ContentDescription = name;
        StateDescription = words(0);
        var minimum = PaperTheme.Dp(context, DesignTokens.Space.X12);
        SetMinimumHeight(minimum);
        ProgressChanged += (_, e) =>
        {
            value = e.Progress - steps;
            StateDescription = words(value);
            if (e.FromUser)
            {
                onChanged(value, false);
            }
        };
        StopTrackingTouch += (_, _) => onChanged(value, true);
    }

    public void Show(int at)
    {
        value = Math.Clamp(at, -steps, steps);
        Progress = value + steps;
        StateDescription = words(value);
    }

    // The track: dotted end to end, a pencil line from the middle to the thumb, and the middle mark.
    private sealed class CentredPencil(Context context) : Drawable
    {
        private readonly Paint line = new(PaintFlags.AntiAlias);
        private readonly Paint dots = new(PaintFlags.AntiAlias) { Color = PaperTheme.InkMuted };

        public override void Draw(Canvas canvas)
        {
            var box = Bounds;
            var density = context.Resources!.DisplayMetrics!.Density;
            var mid = box.ExactCenterY();
            var centre = box.ExactCenterX();
            var at = box.Left + (box.Width() * Level / 10000f);

            dots.SetStyle(Paint.Style.Fill);
            for (var x = (float)box.Left; x <= box.Right; x += 4 * density)
            {
                canvas.DrawCircle(x, mid, 0.7f * density, dots);
            }

            MaterialPainters.Pencil(line, PaperTheme.Ink, density);
            line.SetStyle(Paint.Style.Stroke);
            line.StrokeCap = Paint.Cap.Round;
            line.StrokeWidth = 1.8f * density;
            canvas.DrawLine(centre, mid - (7 * density), centre, mid + (7 * density), line);
            line.StrokeWidth = 2.8f * density;
            canvas.DrawLine(Math.Min(centre, at), mid, Math.Max(centre, at), mid, line);
        }

        protected override bool OnLevelChange(int level)
        {
            InvalidateSelf();
            return true;
        }

        public override void SetAlpha(int alpha) => line.Alpha = alpha;

        public override void SetColorFilter(ColorFilter? colorFilter) => line.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
        public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
    }

    // The thumb: a paper disc ringed in pencil.
    private sealed class PencilKnob(Context context) : Drawable
    {
        private readonly Paint fill = new(PaintFlags.AntiAlias) { Color = PaperTheme.PaperBright };
        private readonly Paint ring = new(PaintFlags.AntiAlias);

        public override int IntrinsicWidth => PaperTheme.Dp(context, DesignTokens.Space.X4);

        public override int IntrinsicHeight => PaperTheme.Dp(context, DesignTokens.Space.X4);

        public override void Draw(Canvas canvas)
        {
            var density = context.Resources!.DisplayMetrics!.Density;
            var box = Bounds;
            var radius = (Math.Min(box.Width(), box.Height()) / 2f) - density;
            canvas.DrawCircle(box.ExactCenterX(), box.ExactCenterY(), radius, fill);
            MaterialPainters.Pencil(ring, PaperTheme.Ink, density);
            ring.SetStyle(Paint.Style.Stroke);
            ring.StrokeWidth = 2 * density;
            canvas.DrawCircle(box.ExactCenterX(), box.ExactCenterY(), radius, ring);
        }

        public override void SetAlpha(int alpha) => ring.Alpha = alpha;

        public override void SetColorFilter(ColorFilter? colorFilter) => ring.SetColorFilter(colorFilter);

#pragma warning disable CS0672 // Opacity is obsolete on newer APIs but still abstract on Drawable.
        public override int Opacity => (int)Format.Translucent;
#pragma warning restore CS0672
    }
}
