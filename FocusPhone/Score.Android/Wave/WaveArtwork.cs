using Android.Content;
using Android.Graphics;
using Codex.Ui;
using Watch.Domain.Wave;

namespace Score;

/// <summary>
/// A track's or an episode's picture shrunk for the wrist's small square (A55, P14 C2), by <see cref="ArtFit"/>'s rules:
/// decoded no larger than it needs, cut square from the middle, scaled to each of <see cref="ArtFit.Sides"/> in turn and
/// written as a JPEG at each of <see cref="ArtFit.Qualities"/> until one fits one message. Written again rather than passed
/// on, so none of the picture's own metadata crosses; held in memory only. Off the main thread: decoding is slow.
/// </summary>
internal static class WaveArtwork
{
    private const string Tag = "Wave";  // not copy: a log tag

    /// <summary>The picture at <paramref name="picture"/> (a file, or a content address the owner picked) as a JPEG that fits, or null.</summary>
    public static byte[]? Shrink(Context context, string picture)
    {
        byte[] original;
        try
        {
            original = Read(context, picture);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Java.Lang.Exception)
        {
            HeadLog.Quiet(Tag, "WAVE a picture for the wrist wouldn’t read", e);
            return null;
        }

        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(original, 0, original.Length, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
        {
            return null;
        }

        var decoding = new BitmapFactory.Options { InSampleSize = ArtFit.SampleFor(bounds.OutWidth, bounds.OutHeight) };
        using var decoded = BitmapFactory.DecodeByteArray(original, 0, original.Length, decoding);
        if (decoded is null)
        {
            return null;
        }

        var (left, top, side) = ArtFit.Square(decoded.Width, decoded.Height);
        // Already square, the picture is cut as it is: the platform would hand the same bitmap back.
        using var cut = side == decoded.Width && side == decoded.Height ? null : Bitmap.CreateBitmap(decoded, left, top, side, side);
        var square = cut ?? decoded;
        foreach (var size in ArtFit.Sides(side))
        {
            using var scaled = size == square.Width ? null : Bitmap.CreateScaledBitmap(square, size, size, true);
            if (Written(scaled ?? square) is { } jpeg)
            {
                return jpeg;
            }
        }
        return null;
    }

    private static byte[] Read(Context context, string picture)
    {
        if (!picture.StartsWith("content:", StringComparison.OrdinalIgnoreCase))
        {
            return File.ReadAllBytes(picture);
        }
        using var stream = context.ContentResolver!.OpenInputStream(Android.Net.Uri.Parse(picture)!)
            ?? throw new IOException("The picture's content address opened nothing.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // The first quality that fits one message.
    private static byte[]? Written(Bitmap bitmap)
    {
        foreach (var quality in ArtFit.Qualities)
        {
            using var jpeg = new MemoryStream();
            if (bitmap.Compress(Bitmap.CompressFormat.Jpeg!, quality, jpeg) && ArtFit.Fits((int)jpeg.Length))
            {
                return jpeg.ToArray();
            }
        }
        return null;
    }
}
