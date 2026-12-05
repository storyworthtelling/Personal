using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Views.Accessibility;
using Watch.Domain.Design;

namespace Watch.Ui.Wear;

/// <summary>
/// Beat's glyph as a view (WD §3; mock: Today's workout, Done): the heartbeat trace in Beat's day colour at the head of
/// the screen. It is the only mark of the app.
/// </summary>
public class BeatGlyphView : View
{
    private const string Name = "Beat"; // not copy: the glyph says which app it is, as an icon's label does

    private bool quiet;

    public BeatGlyphView(Context context)
        : base(context)
    {
        ContentDescription = Name;
    }

    public BeatGlyphView(Context context, IAttributeSet? attrs)
        : base(context, attrs)
    {
        ContentDescription = Name;
    }

    protected BeatGlyphView(IntPtr handle, JniHandleOwnership transfer)
        : base(handle, transfer)
    {
    }

    /// <summary>Drawn faint, as Dash's is when nobody waits.</summary>
    public bool Quiet
    {
        get => quiet;
        set
        {
            quiet = value;
            Invalidate();
        }
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var side = Math.Min(Width, Height);
        if (side <= 0)
        {
            return;
        }
        var colour = WatchPaints.Glass(WatchApp.Beat, WatchPaints.Now());
        GlyphPainter.Beat(canvas, Width / 2f, Height / 2f, side, colour, quiet ? WatchTokens.Light.Quiet : 1);
    }

    public override void OnInitializeAccessibilityNodeInfo(AccessibilityNodeInfo? info)
    {
        base.OnInitializeAccessibilityNodeInfo(info);
        if (info is not null)
        {
            info.ClassName = "android.widget.ImageView";
        }
    }
}
