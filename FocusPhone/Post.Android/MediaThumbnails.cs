using Android.Content;
using Android.Graphics;
using Android.Media;
using Codex.Domain.Timeline;
using Codex.Ui;

namespace Post;

/// <summary>
/// The pictures and clips a correspondence draws in place. Bytes come from where the attachment already is (the
/// system MMS provider, or the Messages bridge) through the same fetch the attachment card opens a file with; what is
/// kept is a decoded thumbnail the width of the screen, in memory only, so scrolling a thread does not fetch again and
/// nothing accumulates on disk (Post is not a file manager).
/// </summary>
internal static class MediaThumbnails
{
    // Past this a clip is not pulled into memory just to take its first frame.
    private const long VideoByteLimit = 25L * 1024 * 1024;
    private const long CacheBudgetBytes = 24L * 1024 * 1024;
    private const int MaxParallelLoads = 3;

    private static readonly object Gate = new();
    private static readonly Dictionary<string, Bitmap> Kept = new(StringComparer.Ordinal);
    private static readonly Queue<string> Order = new();
    private static long keptBytes;
    private static readonly SemaphoreSlim Loads = new(MaxParallelLoads);

    /// <summary>The slot's key: stable for one attachment of one message.</summary>
    public static string KeyOf(TimelineItem item, AttachmentRef attachment) => $"{item.SourceId}|{attachment.Id}";

    /// <summary>
    /// Calls <paramref name="done"/> with the thumbnail, or null when it could not be had (logged once here, never
    /// shown). Safe to call from the main thread: the work runs on the pool.
    /// </summary>
    public static void Load(Context context, TimelineItem item, AttachmentRef attachment, bool isVideo, Action<Bitmap?> done)
    {
        var key = KeyOf(item, attachment);
        if (TryGet(key) is { } cached)
        {
            done(cached);
            return;
        }

        var app = context.ApplicationContext!;
        var targetWidth = app.Resources!.DisplayMetrics!.WidthPixels;
        Task.Run(() =>
        {
            Loads.Wait();
            try
            {
                var bytes = AttachmentCache.Bytes(app, item, attachment);
                var bitmap = isVideo ? FirstFrame(app, key, bytes, targetWidth) : Decode(bytes, targetWidth);
                if (bitmap is not null)
                {
                    Keep(key, bitmap);
                }
                done(bitmap);
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Media", $"Could not draw a {(isVideo ? "clip" : "picture")} in a thread", e);
                done(null);
            }
            finally
            {
                Loads.Release();
            }
        });
    }

    private static Bitmap? Decode(byte[] bytes, int targetWidth)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        if (bounds.OutWidth <= 0)
        {
            return null;
        }
        var sample = 1;
        while (bounds.OutWidth / (sample * 2) >= targetWidth)
        {
            sample *= 2;
        }
        return BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, new BitmapFactory.Options { InSampleSize = sample });
    }

    // The first frame, with a play mark drawn on it so a clip does not read as a still.
    private static Bitmap? FirstFrame(Context context, string key, byte[] bytes, int targetWidth)
    {
        if (bytes.Length > VideoByteLimit)
        {
            return null;
        }

        var directory = new Java.IO.File(context.CacheDir, "media-thumbs");
        directory.Mkdirs();
        var file = System.IO.Path.Combine(directory.AbsolutePath!, $"{Math.Abs(key.GetHashCode())}.clip");
        var retriever = new MediaMetadataRetriever();
        try
        {
            File.WriteAllBytes(file, bytes);
            retriever.SetDataSource(file);
            var frame = retriever.GetFrameAtTime(0);
            return frame is null ? null : WithPlayMark(frame, targetWidth);
        }
        finally
        {
            retriever.Release();
            File.Delete(file);
        }
    }

    private static Bitmap WithPlayMark(Bitmap frame, int targetWidth)
    {
        var scale = frame.Width > targetWidth ? (float)targetWidth / frame.Width : 1f;
        var width = (int)(frame.Width * scale);
        var height = (int)(frame.Height * scale);
        var marked = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!)!;
        var canvas = new Canvas(marked);
        canvas.DrawBitmap(frame, null, new Rect(0, 0, width, height), null);

        var radius = Math.Min(width, height) / 8f;
        var cx = width / 2f;
        var cy = height / 2f;
        using var disc = new Paint(PaintFlags.AntiAlias) { Color = PaperTheme.Paper };
        canvas.DrawCircle(cx, cy, radius, disc);
        using var triangle = new Android.Graphics.Path();
        triangle.MoveTo(cx - radius * 0.3f, cy - radius * 0.5f);
        triangle.LineTo(cx - radius * 0.3f, cy + radius * 0.5f);
        triangle.LineTo(cx + radius * 0.5f, cy);
        triangle.Close();
        using var ink = new Paint(PaintFlags.AntiAlias) { Color = PaperTheme.Ink };
        canvas.DrawPath(triangle, ink);
        return marked;
    }

    private static Bitmap? TryGet(string key)
    {
        lock (Gate)
        {
            return Kept.GetValueOrDefault(key);
        }
    }

    private static void Keep(string key, Bitmap bitmap)
    {
        lock (Gate)
        {
            if (!Kept.TryAdd(key, bitmap))
            {
                return;
            }
            Order.Enqueue(key);
            keptBytes += bitmap.ByteCount;
            // The oldest go first; a bitmap a row is still drawing stays alive through that row's own reference.
            while (keptBytes > CacheBudgetBytes && Order.Count > 1)
            {
                var oldest = Order.Dequeue();
                if (Kept.Remove(oldest, out var dropped))
                {
                    keptBytes -= dropped.ByteCount;
                }
            }
        }
    }
}
