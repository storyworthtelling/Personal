using Android.Graphics;
using Android.Text;
using Android.Text.Style;
using Android.Widget;
using Folio.Domain.Revising;
using Paint = global::Android.Graphics.Paint;

namespace Folio.Android.Pages;

/// <summary>
/// A mark's underline in the chapter editor (board 6): solid for a must, dashed for a should or could, in its
/// severity's colour, drawn under the words it is on. The span's own ends move as the words around it are typed,
/// so the line stays under its words while the chapter is edited.
/// </summary>
internal sealed class MarkUnderlineSpan : Java.Lang.Object, ILineBackgroundSpan
{
    private readonly EditText text;
    private readonly Paint paint;
    private readonly float drop;

    public MarkUnderlineSpan(EditText text, MarkUnderline mark, global::Android.Graphics.Color colour, float density)
    {
        this.text = text;
        Mark = mark;
        drop = 3 * density;
        paint = new Paint(PaintFlags.AntiAlias) { Color = colour, StrokeWidth = 2 * density };
        paint.SetStyle(Paint.Style.Stroke);
        if (!mark.Solid)
            paint.SetPathEffect(new DashPathEffect([5 * density, 3 * density], 0));
    }

    public MarkUnderline Mark { get; }

    public void DrawBackground(
        Canvas canvas, Paint textPaint, int left, int right, int top, int baseline, int bottom,
        Java.Lang.ICharSequence line, int start, int end, int lineNumber)
    {
        if (text.EditableText is not ISpanned spanned || text.Layout is not { } layout)
            return;
        var from = Math.Max(start, spanned.GetSpanStart(this));
        var to = Math.Min(end, spanned.GetSpanEnd(this));
        if (from < 0 || to <= from)
            return;

        var x1 = left + layout.GetPrimaryHorizontal(from);
        // A span running past the line's end is drawn to where its last words stop, not to the margin.
        var lastVisible = to;
        while (lastVisible > from && char.IsWhiteSpace(spanned.CharAt(lastVisible - 1)))
            lastVisible--;
        if (lastVisible <= from)
            return;
        // The place after a wrapped line's last character belongs to the next line, so its own right edge is used.
        var x2 = left + (lastVisible >= layout.GetLineEnd(lineNumber)
            ? layout.GetLineRight(lineNumber)
            : layout.GetPrimaryHorizontal(lastVisible));
        var y = baseline + drop;
        using var path = new global::Android.Graphics.Path();
        path.MoveTo(x1, y);
        path.LineTo(x2, y);
        canvas.DrawPath(path, paint);
    }
}
