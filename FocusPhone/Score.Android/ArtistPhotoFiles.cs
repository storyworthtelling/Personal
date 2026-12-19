using Android.Content;
using Android.Graphics;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// The artists' photos the owner gave, kept in the app's own files (<see cref="ArtistPhotos"/>): copied in once,
/// shrunk to what a page shows, so a photo never depends on a picker's permission lasting.
/// </summary>
internal sealed class ArtistPhotoFiles(Context context)
{
    // The biggest the Artist page draws a photo, at a high-density screen's scale, with room for zoom-free sharpness.
    private const int KeptSidePx = 1024;

    private string Folder => System.IO.Path.Combine(context.FilesDir!.AbsolutePath, ArtistPhotos.Folder);

    public string PathFor(string artist) => System.IO.Path.Combine(Folder, ArtistPhotos.FileName(artist));

    /// <summary>The kept photo's path, or null when the owner hasn't given one.</summary>
    public string? Find(string artist)
    {
        var path = PathFor(artist);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Copies the picked picture in as this artist's photo. Off the UI thread: it reads and encodes.</summary>
    public async Task<bool> SaveAsync(string artist, Android.Net.Uri picked)
    {
        try
        {
            return await Task.Run(() =>
            {
                var resolver = context.ContentResolver!;
                var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
                using (var measuring = resolver.OpenInputStream(picked))
                {
                    BitmapFactory.DecodeStream(measuring, null, bounds);
                }

                using var stream = resolver.OpenInputStream(picked);
                using var bitmap = BitmapFactory.DecodeStream(stream, null, new BitmapFactory.Options
                {
                    InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, KeptSidePx),
                });
                if (bitmap is null)
                {
                    return false;
                }

                Directory.CreateDirectory(Folder);
                var path = PathFor(artist);
                var writing = path + ".part";
                using (var file = File.Create(writing))
                {
                    bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 88, file);
                }

                File.Move(writing, path, overwrite: true);
                CoverCache.Forget(path); // the old photo's decodings are stale now
                return true;
            });
        }
        catch (Exception e) when (e is IOException or Java.Lang.SecurityException or Java.Lang.OutOfMemoryError)
        {
            HeadLog.Warn("Music", "ARTIST PHOTO not kept: " + e.GetType().Name);
            return false;
        }
    }
}
