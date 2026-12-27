using Android.Content;
using Android.Graphics;
using Android.Views;
using Codex.Domain.Post;

namespace Codex.Ui;

/// <summary>
/// A picture seen full size, in Post's viewer (Phase 2, release 1) and a page of a score in Score: pinch to zoom, drag to look around, double tap to zoom in on
/// a point or back out. The geometry is <see cref="ZoomFrame"/>'s, tested off the device; this only draws it.
/// </summary>
public sealed class ZoomPictureView : View, IDrawnControls
{
    private readonly Bitmap picture;
    private readonly ScaleGestureDetector pinch;
    private readonly GestureDetector gestures;
    private readonly Matrix matrix = new();
    private readonly Paint paint = new(PaintFlags.FilterBitmap);
    private ZoomFrame frame;
    private PictureZoom zoom;

    public ZoomPictureView(Context context, Bitmap picture, string description) : base(context)
    {
        this.picture = picture;
        ContentDescription = description;
        frame = new ZoomFrame(0, 0, picture.Width, picture.Height);
        zoom = frame.Fitted();
        pinch = new ScaleGestureDetector(context, new Pinching(this));
        gestures = new GestureDetector(context, new Dragging(this));
    }

    // The whole picture answers a touch (a double tap zooms, a drag looks around), so the tap watch counts it as one.
    public bool HasControlAt(float x, float y) => true;

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        frame = new ZoomFrame(w, h, picture.Width, picture.Height);
        zoom = frame.Fitted();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        matrix.Reset();
        matrix.PostScale(zoom.Scale, zoom.Scale);
        matrix.PostTranslate(zoom.X, zoom.Y);
        canvas.DrawBitmap(picture, matrix, paint);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null)
        {
            return false;
        }
        pinch.OnTouchEvent(e);
        if (!pinch.IsInProgress)
        {
            gestures.OnTouchEvent(e);
        }
        // Zoomed in, the picture keeps the drag; fitted, a parent may have it.
        Parent?.RequestDisallowInterceptTouchEvent(zoom.Scale > frame.Fitted().Scale);
        return true;
    }

    private void Show(PictureZoom next)
    {
        zoom = next;
        Invalidate();
    }

    private sealed class Pinching(ZoomPictureView view) : ScaleGestureDetector.SimpleOnScaleGestureListener
    {
        public override bool OnScale(ScaleGestureDetector detector)
        {
            view.Show(view.frame.Pinch(view.zoom, detector.ScaleFactor, detector.FocusX, detector.FocusY));
            return true;
        }
    }

    private sealed class Dragging(ZoomPictureView view) : GestureDetector.SimpleOnGestureListener
    {
        public override bool OnDown(MotionEvent e) => true;

        public override bool OnScroll(MotionEvent? e1, MotionEvent e2, float distanceX, float distanceY)
        {
            view.Show(view.frame.Pan(view.zoom, -distanceX, -distanceY));
            return true;
        }

        public override bool OnDoubleTap(MotionEvent e)
        {
            view.Show(view.frame.DoubleTap(view.zoom, e.GetX(), e.GetY()));
            return true;
        }
    }
}
