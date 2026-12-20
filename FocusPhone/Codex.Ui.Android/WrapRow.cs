using Android.Content;
using Android.Views;

namespace Codex.Ui;

/// <summary>
/// A row of views, left to right, that carries on onto a new line when the next one doesn't fit (the Waiting page's buttons,
/// board 10). <paramref name="gap"/> is the space between views and between lines, in pixels.
/// </summary>
public sealed class WrapRow(Context context, int gap) : ViewGroup(context)
{
    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        var unbounded = MeasureSpec.GetMode(widthMeasureSpec) == MeasureSpecMode.Unspecified;
        var room = unbounded ? int.MaxValue : width - PaddingLeft - PaddingRight;
        var x = 0;
        var lineHeight = 0;
        var height = 0;
        var widest = 0;

        for (var i = 0; i < ChildCount; i++)
        {
            var child = GetChildAt(i)!;
            if (child.Visibility == ViewStates.Gone)
            {
                continue;
            }

            child.Measure(MeasureSpec.MakeMeasureSpec(room == int.MaxValue ? 0 : room, room == int.MaxValue ? MeasureSpecMode.Unspecified : MeasureSpecMode.AtMost),
                MeasureSpec.MakeMeasureSpec(0, MeasureSpecMode.Unspecified));
            if (x > 0 && x + child.MeasuredWidth > room)
            {
                height += lineHeight + gap;
                x = 0;
                lineHeight = 0;
            }

            x += child.MeasuredWidth + gap;
            widest = Math.Max(widest, x - gap);
            lineHeight = Math.Max(lineHeight, child.MeasuredHeight);
        }

        height += lineHeight;
        SetMeasuredDimension(
            unbounded ? widest + PaddingLeft + PaddingRight : width,
            ResolveSize(height + PaddingTop + PaddingBottom, heightMeasureSpec));
    }

    protected override void OnLayout(bool changed, int l, int t, int r, int b)
    {
        var room = r - l - PaddingLeft - PaddingRight;
        var x = 0;
        var y = PaddingTop;
        var lineHeight = 0;

        for (var i = 0; i < ChildCount; i++)
        {
            var child = GetChildAt(i)!;
            if (child.Visibility == ViewStates.Gone)
            {
                continue;
            }

            if (x > 0 && x + child.MeasuredWidth > room)
            {
                y += lineHeight + gap;
                x = 0;
                lineHeight = 0;
            }

            child.Layout(PaddingLeft + x, y, PaddingLeft + x + child.MeasuredWidth, y + child.MeasuredHeight);
            x += child.MeasuredWidth + gap;
            lineHeight = Math.Max(lineHeight, child.MeasuredHeight);
        }
    }
}
