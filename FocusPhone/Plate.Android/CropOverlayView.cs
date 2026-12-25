using Android.Content;
using Android.Graphics;
using Android.Views;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>
/// The interactive half of the crop: a dimmed scrim outside the current rectangle, a clear
/// window inside it, and the frame drawn in grease pencil (the Plate card's approved board 1) — a
/// bracket at each corner and a handle across each edge, any of which can be dragged, the one held
/// drawn red and the thirds pencilled in only while a finger is down. Sits over <c>window</c> (the
/// picture's own ImageView) at the same bounds, so it has to work out for itself where
/// FitCenter actually drew the picture — <see cref="DisplayRect"/> is that arithmetic,
/// mirroring what the ImageView does internally so a dragged handle lands on the picture
/// rather than on the letterboxed strip beside it.
///
/// <para>The touch maths itself — which corner a touch grabs, and where a drag moves it — is
/// <see cref="CropGesture"/>, pure and unit-tested; this view only converts screen pixels into
/// the picture's own pixel space and back. Validity is decided in exactly one place:
/// <see cref="PhotoEdit.CropTo"/>, which this view calls on every move rather than checking
/// the box itself, so a drag that crosses over itself simply stops rather than inverting.</para>
///
/// <para>Only the scrim redraws while a finger is down — cheap Canvas work, no bitmap
/// touched — so the rectangle feels live without re-cropping the full-resolution picture on
/// every move. The real pixels are only re-cropped once, when the finger lifts.</para>
/// </summary>
public sealed class CropOverlayView : View
{
    private const int HandleTouchRadiusDp = 32;

    private readonly int imageWidth;
    private readonly int imageHeight;
    private readonly Action<PhotoEdit> onReleased;

    private readonly Paint scrim = new() { AntiAlias = true };
    private readonly Paint crayon = new() { AntiAlias = true };

    private PhotoEdit workingEdit = PhotoEdit.None;
    private CropHandle? dragging;

    public CropOverlayView(Context context, int imageWidth, int imageHeight, Action<PhotoEdit> onReleased)
        : base(context)
    {
        this.imageWidth = imageWidth;
        this.imageHeight = imageHeight;
        this.onReleased = onReleased;

        // The frame is a drag, which TalkBack cannot do; it is named so the screen is not silent, and the editor's
        // own buttons remain the way through for someone who cannot drag (audit W9.3).
        ContentDescription = "Crop frame. Drag a corner or an edge to crop the picture.";

        scrim.Color = new Color(PaperTheme.Ink.R, PaperTheme.Ink.G, PaperTheme.Ink.B, (byte)140);
    }

    /// <summary>Whether a drag is under way, for the editor to hold the window still meanwhile.</summary>
    public bool Dragging => dragging is not null;

    /// <summary>
    /// Starts (or restarts) a drag from the given edit's own crop box — called when Free
    /// crop is switched on, and whenever something else (Square, Portrait, Turn) changed the
    /// crop while the handles were hidden, so a drag never resumes from a stale rectangle.
    /// </summary>
    public void Sync(PhotoEdit current)
    {
        workingEdit = current;
        Invalidate();
    }

    // Where FitCenter actually draws the picture inside this view's bounds — letterboxed to
    // whichever dimension is tighter, then centred in the other.
    private RectF DisplayRect()
    {
        if (Width <= 0 || Height <= 0 || imageWidth <= 0 || imageHeight <= 0)
        {
            return new RectF(0, 0, Width, Height);
        }

        var scale = Math.Min((float)Width / imageWidth, (float)Height / imageHeight);
        var drawWidth = imageWidth * scale;
        var drawHeight = imageHeight * scale;
        var left = (Width - drawWidth) / 2f;
        var top = (Height - drawHeight) / 2f;
        return new RectF(left, top, left + drawWidth, top + drawHeight);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var display = DisplayRect();
        var box = workingEdit.Crop;
        var crop = new RectF(
            display.Left + ((float)box.Left * display.Width()),
            display.Top + ((float)box.Top * display.Height()),
            display.Left + ((float)box.Right * display.Width()),
            display.Top + ((float)box.Bottom * display.Height()));

        // Four strips rather than one scrim rectangle with a hole cut in it — a Path with an
        // even-odd fill rule is one more thing to get backwards than four DrawRect calls.
        canvas.DrawRect(display.Left, display.Top, display.Right, crop.Top, scrim);
        canvas.DrawRect(display.Left, crop.Bottom, display.Right, display.Bottom, scrim);
        canvas.DrawRect(display.Left, crop.Top, crop.Left, crop.Bottom, scrim);
        canvas.DrawRect(crop.Right, crop.Top, display.Right, crop.Bottom, scrim);

        var density = Context!.Resources!.DisplayMetrics!.Density;
        if (dragging is not null)
        {
            // The thirds, pencilled in only while a finger is down.
            var thirds = new List<CrayonStroke>();
            for (var third = 1; third <= 2; third++)
            {
                var x = (crop.Left + (crop.Width() * third / 3f)) / density;
                var y = (crop.Top + (crop.Height() * third / 3f)) / density;
                thirds.Add(new CrayonStroke([new(x, crop.Top / density), new(x, crop.Bottom / density)], 1.4f, 0.75f));
                thirds.Add(new CrayonStroke([new(crop.Left / density, y), new(crop.Right / density, y)], 1.4f, 0.75f));
            }
            CrayonInk.Strokes(canvas, thirds, PaperTheme.PaperBright, density, crayon);
        }

        var strokes = EditorDrawing.CropFrame(
            crop.Left / density, crop.Top / density, crop.Right / density, crop.Bottom / density);
        // An ink shadow under the paper-white grease pencil, so the frame reads on a light picture and a dark one.
        CrayonInk.Strokes(canvas,
            [.. strokes.Select(stroke => stroke with { WidthDp = stroke.WidthDp + 2.4f, Strength = 0.55f })],
            PaperTheme.Ink, density, crayon);
        var held = HeldStroke(dragging);
        CrayonInk.Strokes(canvas, [.. strokes.Where((_, index) => index != held)], PaperTheme.PaperBright, density, crayon);
        if (held >= 0)
        {
            CrayonInk.Strokes(canvas, [strokes[held] with { WidthDp = strokes[held].WidthDp + 1f }],
                PaperTheme.ProblemMark, density, crayon);
        }
    }

    // Which of EditorDrawing.CropFrame's strokes the held corner or edge is: the box, then the corners clockwise from
    // the top left, then the top, bottom, left and right handles.
    private static int HeldStroke(CropHandle? handle) => handle switch
    {
        CropHandle.TopLeft => 1,
        CropHandle.TopRight => 2,
        CropHandle.BottomRight => 3,
        CropHandle.BottomLeft => 4,
        CropHandle.Top => 5,
        CropHandle.Bottom => 6,
        CropHandle.Left => 7,
        CropHandle.Right => 8,
        _ => -1,
    };

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
        {
            return false;
        }

        var display = DisplayRect();
        if (display.Width() <= 0 || display.Height() <= 0)
        {
            return false;
        }

        // Into the picture's OWN pixel space, not this view's — CropGesture knows nothing
        // about how big the view happens to be on this particular phone.
        var imageX = (e.GetX() - display.Left) / display.Width() * imageWidth;
        var imageY = (e.GetY() - display.Top) / display.Height() * imageHeight;

        switch (e.Action)
        {
            case MotionEventActions.Down:
                var touchRadius = PaperTheme.Dp(Context!, HandleTouchRadiusDp) / display.Width() * imageWidth;
                dragging = CropGesture.Nearest(
                    workingEdit.Crop, imageWidth, imageHeight, imageX, imageY, touchRadius);
                Parent?.RequestDisallowInterceptTouchEvent(dragging is not null);
                Invalidate();
                return dragging is not null;

            case MotionEventActions.Move:
                if (dragging is null)
                {
                    return false;
                }

                var candidate = CropGesture.Moved(
                    workingEdit.Crop, dragging.Value, imageWidth, imageHeight, imageX, imageY);
                workingEdit = workingEdit.CropTo(candidate);
                Invalidate();
                return true;

            case MotionEventActions.Up:
            case MotionEventActions.Cancel:
                Parent?.RequestDisallowInterceptTouchEvent(false);
                if (dragging is not null)
                {
                    dragging = null;
                    onReleased(workingEdit);
                }
                return true;

            default:
                return base.OnTouchEvent(e);
        }
    }
}
