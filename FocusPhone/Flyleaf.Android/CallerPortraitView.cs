using Android.Content;
using Android.Graphics;
using Android.Views;
using Codex.Domain.Calls;
using Codex.Domain.Design;
using Codex.Ui;

namespace Flyleaf;

/// <summary>
/// The caller's face on the answer screen (round four): their contact card's photo cut to a circle, else their initials on a
/// paper-shade disc, else a question mark for a number. Not tappable, and silent to TalkBack, since the name is read below it.
/// </summary>
public sealed class CallerPortraitView : View
{
    private readonly Paint disc = new(PaintFlags.AntiAlias) { Color = PaperTheme.PaperShade };
    private readonly Paint letters;
    private readonly Paint picture = new(PaintFlags.AntiAlias | PaintFlags.FilterBitmap);
    private readonly Android.Graphics.Path circle = new();
    private Bitmap? photo;
    private string initials = "?";

    public CallerPortraitView(Context context) : base(context)
    {
        letters = new Paint(PaintFlags.AntiAlias)
        {
            Color = PaperTheme.InkSoft,
            TextAlign = Paint.Align.Center,
        };
        letters.SetTypeface(PaperTheme.SerifSemibold(context));
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    public void Show(string caller, byte[]? jpeg)
    {
        initials = CallerBrief.Initials(caller);
        var decoded = jpeg is null ? null : BitmapFactory.DecodeByteArray(jpeg, 0, jpeg.Length);
        if (decoded is not null || jpeg is null)
        {
            photo?.Recycle();
            photo = decoded;
        }
        Invalidate();
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var size = Math.Min(Width, Height);
        var radius = size / 2f;
        var cx = Width / 2f;
        var cy = Height / 2f;
        if (photo is not null)
        {
            circle.Reset();
            circle.AddCircle(cx, cy, radius, Android.Graphics.Path.Direction.Cw!);
            canvas.Save();
            canvas.ClipPath(circle);
            var side = Math.Min(photo.Width, photo.Height);
            var source = new Rect((photo.Width - side) / 2, (photo.Height - side) / 2, (photo.Width + side) / 2, (photo.Height + side) / 2);
            canvas.DrawBitmap(photo, source, new RectF(cx - radius, cy - radius, cx + radius, cy + radius), picture);
            canvas.Restore();
            return;
        }

        canvas.DrawCircle(cx, cy, radius, disc);
        letters.TextSize = Math.Min(size * 0.36f, DesignTokens.TypeSp.Display * Resources!.DisplayMetrics!.Density);
        canvas.DrawText(initials, cx, cy - (letters.Descent() + letters.Ascent()) / 2f, letters);
    }
}
