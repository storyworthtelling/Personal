using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Accessibility;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Design;
using Watch.Domain.Kit;
using Watch.Ui.Wear;

namespace Dash.Wear;

/// <summary>
/// A photo seen whole (Release 2, the owner's approved mock-up "See a photo"): a tap on a photo in a conversation opens it
/// here, the whole picture fitted to the round glass (<see cref="WholePhotoFrame"/>) with who sent it and when under it.
/// The copy the conversation already holds shows at once, dimmed, with "Opening the photo." while Post sends a sharper one
/// (<see cref="DashWholePhotoAsk"/>); if that doesn't come the held copy is shown fully and one sentence says why. The crown
/// zooms and a finger drags the zoomed picture (<see cref="PhotoZoom"/>); swiping back returns to the conversation. The
/// sharper copy is held by this screen only, in memory, never written down.
/// </summary>
[Activity(Name = WatchIdentity.DashPhotoActivityName, Exported = false)]
public sealed class PhotoActivity : Activity
{
    private WholePhotoView picture = null!;
    private WatchTextView line = null!;
    private string id = string.Empty;
    private string caption = string.Empty;

    public static Intent For(Context context, string id, string? from, DateTimeOffset at) =>
        new Intent(context, typeof(PhotoActivity))
            .PutExtra(DashExtras.Photo, id)
            .PutExtra(DashExtras.From, from)
            .PutExtra(DashExtras.At, at.ToUnixTimeMilliseconds());

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        id = Intent?.GetStringExtra(DashExtras.Photo) ?? string.Empty;
        if (!DashIds.IsAttachment(id))
        {
            DashLog.Warn("DASH a photo was opened with no attachment");
            Finish();
            return;
        }
        var from = Intent?.GetStringExtra(DashExtras.From);
        var at = DateTimeOffset.FromUnixTimeMilliseconds(Intent?.GetLongExtra(DashExtras.At, 0) ?? 0);
        var when = WhenWords.Relative(at, DateTimeOffset.UtcNow, TimeZoneInfo.Local);
        caption = DashWords.Caption(from, when);

        var round = new Round(this);
        var root = new FrameLayout(this);
        root.SetBackgroundColor(WatchPaints.Of(WatchTokens.Ground));
        picture = new WholePhotoView(this) { ContentDescription = DashWords.Photo(from, when) };
        root.AddView(picture, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        line = new WatchTextView(this) { Type = WatchType.Small, Tone = WatchTone.Soft };
        line.ImportantForAccessibility = ImportantForAccessibility.No;
        root.AddView(line, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = Math.Max(0, round.Px(WholePhotoFrame.CaptionCentre) - line.LineHeight / 2),
        });
        SetContentView(root);
        picture.RequestFocus();

        if (PhotoBook.Held.Get(id) is { } held)
        {
            picture.Show(held, dim: true);
        }
        line.Sentence = DashWords.OpeningPhoto;

        var context = ApplicationContext!;
        var ask = new DashWholePhotoAsk(id);
        Screens.WhenAnswered(this, Task.Run(() => PostLink.Shared.AskAsync(context, ask)), Answered);
    }

    private void Answered(DashReply reply)
    {
        if (reply.Answer is DashWholePhoto whole)
        {
            picture.Show(whole.Jpeg, dim: false);
            line.Label = caption;
            return;
        }

        // The sharper copy didn't come: the held one is the picture, and the line says why it isn't sharper.
        var trouble = reply.Trouble ?? DashTrouble.Unreadable;
        DashLog.Warn("DASH a whole photo didn’t come; the conversation’s copy instead");
        if (PhotoBook.Held.Get(id) is { } held)
        {
            picture.Show(held, dim: false);
        }
        line.Sentence = DashWords.For(trouble);
    }
}

/// <summary>
/// The whole picture on the glass (Release 2): fitted inside the round (<see cref="WholePhotoFrame"/>), never cropped or
/// stretched; zoomed by the crown and moved by a finger (<see cref="PhotoZoom"/>), with an arc at the right edge saying
/// how far in it is. Bytes are decoded off the main thread and held for this screen only.
/// </summary>
public sealed class WholePhotoView : View
{
    private Bitmap? bitmap;
    private bool dimmed;
    private PhotoZoom zoom = PhotoZoom.Whole;
    private float lastX;
    private float lastY;
    private int decoding;

    public WholePhotoView(Context context)
        : base(context)
    {
        Setup();
    }

    public WholePhotoView(Context context, IAttributeSet? attrs)
        : base(context, attrs)
    {
        Setup();
    }

    private WholePhotoView(IntPtr handle, JniHandleOwnership transfer)
        : base(handle, transfer)
    {
    }

    /// <summary>The picture to show, decoded on the pool; a later call wins over an earlier one still decoding.</summary>
    public void Show(byte[] jpeg, bool dim)
    {
        var mine = Interlocked.Increment(ref decoding);
        Task.Run(() => BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length)).ContinueWith(
            done =>
            {
                if (done.IsFaulted)
                {
                    DashLog.Quiet("DASH a whole photo wouldn’t decode", done.Exception!.GetBaseException());
                    return;
                }
                Post(() =>
                {
                    if (mine != Volatile.Read(ref decoding) || done.Result is not { } decoded)
                    {
                        return;
                    }
                    bitmap = decoded;
                    dimmed = dim;
                    Invalidate();
                });
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        if (bitmap is not { Width: > 0, Height: > 0 } shown || Width <= 0 || Height <= 0)
        {
            return;
        }

        var radius = Math.Min(Width, Height) / 2f;
        var frame = WholePhotoFrame.Fit((double)shown.Width / shown.Height);
        var width = (float)(frame.Width * radius * zoom.Scale);
        var height = (float)(frame.Height * radius * zoom.Scale);
        var centreX = (float)(frame.CentreX * radius + zoom.PanX * frame.Width * radius);
        var centreY = (float)(frame.CentreY * radius + zoom.PanY * frame.Height * radius);

        using var glass = new Android.Graphics.Path();
        glass.AddCircle(Width / 2f, Height / 2f, radius, Android.Graphics.Path.Direction.Cw!);
        canvas.Save();
        canvas.ClipPath(glass);
        using var paint = new Paint(PaintFlags.AntiAlias | PaintFlags.FilterBitmap) { Alpha = dimmed ? 140 : 255 };
        canvas.DrawBitmap(shown, null, new RectF(centreX - width / 2, centreY - height / 2, centreX + width / 2, centreY + height / 2), paint);
        canvas.Restore();

        if (zoom.Depth > 0)
        {
            // How far in: a short arc at the right edge, the faint track and the lit part (mock: Zoomed in).
            var inset = radius * 0.07f;
            var oval = new RectF(Width / 2f - radius + inset, Height / 2f - radius + inset, Width / 2f + radius - inset, Height / 2f + radius - inset);
            const float Sweep = 57f;
            using var track = WatchPaints.Stroke(WatchTokens.Neutral.Soft, radius * 0.03f, alpha: 0.35);
            using var lit = WatchPaints.Stroke(WatchTokens.Neutral.Ink, radius * 0.03f);
            canvas.DrawArc(oval, -Sweep / 2, Sweep, false, track);
            canvas.DrawArc(oval, -Sweep / 2, (float)(Sweep * zoom.Depth), false, lit);
        }
    }

    /// <summary>The crown zooms in and out, one step a detent.</summary>
    public override bool OnGenericMotionEvent(MotionEvent? e)
    {
        if (e is null || e.Action != MotionEventActions.Scroll || !e.IsFromSource(InputSourceType.RotaryEncoder))
        {
            return base.OnGenericMotionEvent(e);
        }
        var detents = -Math.Sign(e.GetAxisValue(Axis.Scroll));
        if (detents != 0)
        {
            zoom = zoom.Turned(detents);
            Invalidate();
        }
        return true;
    }

    /// <summary>A finger drags the zoomed picture; at the whole picture a drag does nothing, so swiping back still leaves.</summary>
    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || bitmap is not { Width: > 0, Height: > 0 } shown)
        {
            return base.OnTouchEvent(e);
        }
        switch (e.ActionMasked)
        {
            case MotionEventActions.Down:
                lastX = e.GetX();
                lastY = e.GetY();
                return zoom.Scale > 1;
            case MotionEventActions.Move when zoom.Scale > 1:
                var radius = Math.Min(Width, Height) / 2f;
                var frame = WholePhotoFrame.Fit((double)shown.Width / shown.Height);
                zoom = zoom.Dragged((e.GetX() - lastX) / (frame.Width * radius), (e.GetY() - lastY) / (frame.Height * radius));
                lastX = e.GetX();
                lastY = e.GetY();
                Invalidate();
                return true;
            default:
                return base.OnTouchEvent(e);
        }
    }

    /// <summary>TalkBack reads it as a picture, and zooms it with the scroll actions, as the crown does.</summary>
    public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
    {
        base.OnInitializeAccessibilityNodeInfo(info);
        if (info is null)
        {
            return;
        }
        info.ClassName = "android.widget.ImageView";
        if (zoom.Scale < PhotoZoom.MostScale)
        {
            info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollForward);
        }
        if (zoom.Scale > 1)
        {
            info.AddAction(AccessibilityNodeInfo.AccessibilityAction.ActionScrollBackward);
        }
    }

    public override bool PerformAccessibilityAction(Android.Views.Accessibility.Action action, Bundle? arguments)
    {
        var units = action switch
        {
            Android.Views.Accessibility.Action.ScrollForward => 1,
            Android.Views.Accessibility.Action.ScrollBackward => -1,
            _ => 0,
        };
        if (units == 0)
        {
            return base.PerformAccessibilityAction(action, arguments);
        }
        zoom = zoom.Turned(units);
        Invalidate();
        return true;
    }

    private void Setup()
    {
        // The crown reaches a focused view (WD §9).
        Focusable = true;
        FocusableInTouchMode = true;
        ImportantForAccessibility = ImportantForAccessibility.Yes;
    }
}
