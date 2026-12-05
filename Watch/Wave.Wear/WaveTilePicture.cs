using Android.Content;
using Android.Graphics;
using Android.Text;
using Watch.Domain.Design;
using Watch.Domain.Kit;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// The Now playing tile drawn as the mockup draws it (W-6.1.7, A72; mock: Tile: Now playing): true black, Wave's sine in its
/// colour of the hour, faint along its length and bright as far as the item played, as tall as the volume, a still line when
/// paused and dimmed when it needs the phone; the title under it in the grey, and where it plays under that. Each at its place in
/// fractions of the radius (<see cref="WaveLayout"/>). Drawn into a picture because a tile's own text is set in the system's
/// font, and the watch's words are IBM Plex Mono (WD §5). Nothing is written down: the picture is held in memory.
/// </summary>
internal static class WaveTilePicture
{
    private const int Quality = 100; // not copy: PNG is lossless, and the platform reads the quality only for a lossy format

    public static byte[] Draw(Context context, WaveTileFace face, int width, int height, TimeOnly now)
    {
        var radius = Math.Min(width, height) / 2f;
        using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
        using var canvas = new Canvas(bitmap);
        canvas.DrawColor(WatchPaints.Of(WatchTokens.Ground));

        var frame = new WaveFrame(WaveGeometry.LeftOn(radius) + (width / 2f - radius), radius * WaveGeometry.Span, WaveLayout.TileWaveCentre * radius);
        var amplitude = NowPlayingTile.Amplitude(face) * radius;
        var colour = WatchPaints.Glass(WatchApp.Wave, now);
        var stroke = (float)(radius * WaveGeometry.Stroke);
        var light = face.Dim ? WatchTokens.Light.WaveAway : 1;

        using (var all = WatchPaints.Line(WaveGeometry.Points(frame, amplitude, face.Flat)))
        using (var faint = WatchPaints.Stroke(colour, stroke, WatchTokens.Light.Unplayed * light))
        {
            if (all is not null)
            {
                canvas.DrawPath(all, faint);
            }
        }
        using (var bright = WatchPaints.Line(WaveGeometry.Bright(frame, amplitude, face.Flat, face.Progress)))
        using (var lit = WatchPaints.Stroke(colour, stroke, light, (float)(radius * WaveGeometry.Glow)))
        {
            if (bright is not null)
            {
                canvas.DrawPath(bright, lit);
            }
        }

        var lineWidth = (int)(WaveLayout.TileTextWidth * radius);
        if ((face.Sentence ?? face.Title) is { } words)
        {
            using var title = WatchPaints.Words(context, WatchType.Small, WatchWeight.Medium, WatchTokens.Neutral.Soft);
            Words(canvas, title, words, lineWidth, width, (float)(WaveLayout.TileTitleCentre * radius));
        }
        if (face.Sentence is null && face.Where is { } where)
        {
            var alpha = where == WaveWords.NeedsPhone ? WatchTokens.Light.WaveNeed : WatchTokens.Light.WaveLine;
            using var quiet = WatchPaints.Words(context, WatchType.Small, WatchWeight.Regular, WatchTokens.Neutral.Soft, alpha);
            Words(canvas, quiet, where, lineWidth, width, (float)(WaveLayout.TileLineCentre * radius));
        }

        using var png = new MemoryStream();
        bitmap.Compress(Bitmap.CompressFormat.Png!, Quality, png);
        return png.ToArray();
    }

    // One line of words centred across the screen on the given height, cut at its end rather than shrunk (WD §5).
    private static void Words(Canvas canvas, TextPaint paint, string words, int lineWidth, int width, float centre)
    {
        using var layout = StaticLayout.Builder.Obtain(words, 0, words.Length, paint, lineWidth)!
            .SetAlignment(Layout.Alignment.AlignCenter!)!
            .SetMaxLines(1)!
            .SetEllipsize(TextUtils.TruncateAt.End)!
            .Build()!;
        canvas.Save();
        canvas.Translate((width - lineWidth) / 2f, centre - layout.Height / 2f);
        layout.Draw(canvas);
        canvas.Restore();
    }
}
