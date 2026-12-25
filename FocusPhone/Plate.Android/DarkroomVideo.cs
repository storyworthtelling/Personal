using Android.Content;
using Android.Graphics;
using Android.Media;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Ui;
using Storyworthtelling.Materials.Android;
using Storyworthtelling.Time;

namespace Plate;

/// <summary>How long a video plays, read off its own file; zero when the phone can't say.</summary>
internal static class ClipLength
{
    public static TimeSpan Read(string path)
    {
        try
        {
            using var reader = new MediaMetadataRetriever();
            reader.SetDataSource(path);
            return long.TryParse(reader.ExtractMetadata(MetadataKey.Duration), out var milliseconds) && milliseconds > 0
                ? TimeSpan.FromMilliseconds(milliseconds)
                : TimeSpan.Zero;
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A video's length couldn't be read", e); // not copy: a log line
            return TimeSpan.Zero;
        }
    }

    /// <summary>A frame to show on the tile, sized for it; null when the phone can't draw one.</summary>
    public static Bitmap? Thumbnail(Java.IO.File file, int side)
    {
        try
        {
            return ThumbnailUtils.CreateVideoThumbnail(file, new Android.Util.Size(side, side), null);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A video's tile couldn't be drawn", e); // not copy: a log line
            return null;
        }
    }
}

/// <summary>
/// The pencilled film-strip edges over a video's tile (owner's choice B, Dec 2026): a strip of ink down each side with
/// paper holes punched along it (<see cref="FilmStrip"/>), and a pencil line where each strip meets the picture.
/// Decorative: the tile says what it is aloud.
/// </summary>
internal sealed class FilmStripView : View
{
    private readonly Paint strip = new() { AntiAlias = true };
    private readonly Paint hole = new() { AntiAlias = true };
    private readonly Paint edge = new() { AntiAlias = true };
    private readonly float density;

    public FilmStripView(Context context) : base(context)
    {
        density = context.Resources!.DisplayMetrics!.Density;
        strip.Color = PaperTheme.Ink;
        strip.Alpha = 160;
        hole.Color = PaperTheme.Paper;
        MaterialPainters.Pencil(edge, PaperTheme.Ink, density);
        ImportantForAccessibility = ImportantForAccessibility.No;
    }

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        var width = FilmStrip.WidthDp * density;
        var inset = (FilmStrip.WidthDp - FilmStrip.HoleDp) / 2f * density;
        var holeSide = FilmStrip.HoleDp * density;
        foreach (var left in new[] { 0f, Width - width })
        {
            canvas.DrawRect(left, 0, left + width, Height, strip);
            foreach (var spot in FilmStrip.Holes(Height / density))
            {
                var top = spot.TopDp * density;
                canvas.DrawRect(left + inset, top, left + inset + holeSide, top + holeSide, hole);
            }
        }
        canvas.DrawLine(width, 0, width, Height, edge);
        canvas.DrawLine(Width - width, 0, Width - width, Height, edge);
    }
}

/// <summary>A video's length on a paper slip in the tile's corner, tilted a little as if laid there by hand.</summary>
internal static class LengthSlip
{
    public static TextView For(Context context, TimeSpan length) => Words(context, Quantities.Clip(length));

    /// <summary>A slip with any words on it, as a burst's count (board 6).</summary>
    public static TextView Words(Context context, string words)
    {
        var slip = PaperUi.Label(context, words);
        slip.Background = PaperUi.Outline(context, PaperTheme.Paper, PaperTheme.Hairline, 0);
        var x = PaperTheme.Dp(context, DesignTokens.Space.X1);
        slip.SetPadding(x, 0, x, 0);
        slip.Rotation = -1.5f;
        slip.ImportantForAccessibility = ImportantForAccessibility.No;
        return slip;
    }
}
