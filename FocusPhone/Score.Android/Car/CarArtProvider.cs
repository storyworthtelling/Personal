using Android.App;
using Android.Content;
using Android.Database;
using Android.Graphics;
using Android.OS;
using Codex.Domain.Car;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Ui;
using Uri = Android.Net.Uri;

namespace Score;

/// <summary>
/// The pictures on the car's screen: a song's cover, a show's logo, an artist's photo. Android Auto takes only a content
/// address, so each is served here, shrunk, to the apps <see cref="Grant"/> names and nobody else. Each is found by its key
/// (<see cref="CarArt"/>), never by a path.
/// </summary>
[ContentProvider(
    ["${applicationId}.carart"],
    Name = Codex.Domain.Policy.PolicyContext.AudioPackage + ".CarArtProvider",
    Exported = false,
    GrantUriPermissions = true)]
public class CarArtProvider : ContentProvider
{
    private const string Folder = "art"; // not copy: part of an address
    private const string Tag = "Car";    // not copy: a log tag

    public static Uri For(Context context, string key) => Base(context).BuildUpon()!.AppendPath(key)!.Build()!;

    /// <summary>Lets the car read every picture here while it is connected.</summary>
    public static void Grant(Context context)
    {
        foreach (var guest in CarGuests.Everyone)
        {
            try
            {
                context.GrantUriPermission(guest, Base(context), ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantPrefixUriPermission);
            }
            catch (Exception e) when (e is Java.Lang.Exception)
            {
                HeadLog.Quiet(Tag, "CAR the pictures couldn’t be shared", e); // not installed, most likely
            }
        }
    }

    private static Uri Base(Context context) => Uri.Parse($"content://{context.PackageName}.carart/{Folder}")!;

    public override bool OnCreate() => true;

    // Called on a binder thread, so a show's logo may be fetched here the first time it is asked for.
    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode)
    {
        var path = uri.LastPathSegment is { } key && Context is { } context ? CarPictures.Find(context, key) : null;
        return path is null
            ? throw new Java.IO.FileNotFoundException("No picture for that.")
            : ParcelFileDescriptor.Open(new Java.IO.File(path), ParcelFileMode.ReadOnly);
    }

    public override string? GetType(Uri uri) => "image/jpeg"; // not copy: a media type

    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder) => null;

    public override Uri? Insert(Uri uri, ContentValues? values) => null;

    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;

    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;
}

/// <summary>A picture by its key, shrunk once to what a car's screen shows and kept in the cache. Off the main thread.</summary>
internal static class CarPictures
{
    private const int SidePx = 512;
    private const int Quality = 85;
    private const string Tag = "Car"; // not copy: a log tag

    private static readonly TimeSpan LogoWait = TimeSpan.FromSeconds(8);

    /// <summary>The shrunk picture's path, or null when there is none.</summary>
    public static string? Find(Context context, string key)
    {
        try
        {
            return Source(context, key) is { } source ? Shrunk(context, source) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.OperationCanceledException or Java.Lang.Exception)
        {
            HeadLog.Quiet(Tag, "CAR a picture wouldn’t read", e);
            return null;
        }
    }

    private static string? Source(Context context, string key)
    {
        var shelf = CarReads.Held(context);
        if (key.StartsWith(CarArt.ShowPrefix, StringComparison.Ordinal))
        {
            var feed = key[CarArt.ShowPrefix.Length..];
            var logos = new PodcastArtworkCache(context);
            if (logos.ExistingPath(feed) is { } held)
            {
                return held;
            }
            var address = shelf.Episodes.FirstOrDefault(episode => episode.FeedId == feed && !string.IsNullOrWhiteSpace(episode.ImageUrl))?.ImageUrl;
            using var wait = new CancellationTokenSource(LogoWait);
            return logos.PathAsync(feed, address, wait.Token).GetAwaiter().GetResult();
        }
        if (key.StartsWith(CarArt.ArtistPrefix, StringComparison.Ordinal))
        {
            var artist = key[CarArt.ArtistPrefix.Length..];
            return new ArtistPhotoFiles(context).Find(artist)
                ?? shelf.Catalog.TracksByArtist(artist).Select(track => Cover(context, shelf, track)).FirstOrDefault(cover => cover is not null);
        }
        return key.StartsWith(CarArt.SongPrefix, StringComparison.Ordinal) && shelf.Song(key[CarArt.SongPrefix.Length..]) is { } song
            ? Cover(context, shelf, song)
            : null;
    }

    // The owner's own picture for the album, else the song's, as on Playing.
    private static string? Cover(Context context, CarShelf shelf, Track track) =>
        Held(new ArtworkOverrideStore(context).Resolve(ArtworkOverrides.AlbumKey(track))) ?? Held(shelf.Catalog.ArtRefFor(track.Id));

    private static string? Held(string? picture) =>
        string.IsNullOrWhiteSpace(picture) ? null
        : IsAddress(picture) || File.Exists(picture) ? picture
        : null;

    private static bool IsAddress(string picture) => picture.StartsWith("content:", StringComparison.OrdinalIgnoreCase);

    private static string? Shrunk(Context context, string source)
    {
        var folder = System.IO.Path.Combine(context.CacheDir!.AbsolutePath, "car-art"); // not copy: a folder name
        var stamp = IsAddress(source) ? 0 : File.GetLastWriteTimeUtc(source).Ticks;
        var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes($"{source}|{stamp}")))[..32];
        var path = System.IO.Path.Combine(folder, name + ".jpg");
        if (File.Exists(path))
        {
            return path;
        }

        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        using (var measuring = Open(context, source))
        {
            BitmapFactory.DecodeStream(measuring, null, bounds);
        }
        using var reading = Open(context, source);
        using var bitmap = BitmapFactory.DecodeStream(reading, null, new BitmapFactory.Options
        {
            InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, SidePx),
        });
        if (bitmap is null)
        {
            return null;
        }

        // Written beside and moved into place, so a picture asked for twice at once is never read half written.
        System.IO.Directory.CreateDirectory(folder);
        var part = $"{path}.{Guid.NewGuid():N}";
        using (var writing = File.Create(part))
        {
            bitmap.Compress(Bitmap.CompressFormat.Jpeg!, Quality, writing);
        }
        File.Move(part, path, overwrite: true);
        return path;
    }

    private static Stream Open(Context context, string source) => IsAddress(source)
        ? context.ContentResolver!.OpenInputStream(Uri.Parse(source)!) ?? throw new IOException("The picture’s address opened nothing.")
        : File.OpenRead(source);
}
