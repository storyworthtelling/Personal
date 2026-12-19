using Android.Content;
using Android.Graphics;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// The artists' photos, kept in the app's own files (<see cref="ArtistPhotos"/>): the owner's own, copied in once, or
/// one found for them (their official site first, otherwise the music service, <see cref="ArtistPhotoFinder"/>),
/// each shrunk to what a page shows, with a book of where each came from and which artists had none
/// (<see cref="ArtistPhotoBook"/>). Every kept photo is backed up to Drive and brought back to a phone without it
/// (<see cref="ArtistPhotoSync"/>, which this shelf serves).
/// </summary>
internal sealed class ArtistPhotoFiles(Context context) : IArtistPhotoShelf
{
    // The biggest the Artist page draws a photo, at a high-density screen's scale, with room for zoom-free sharpness.
    private const int KeptSidePx = 1024;

    // A found picture narrower than this is a logo or an icon, not a photo of them.
    private const int FoundShortSidePx = 300;

    private const string BookName = "book.json"; // not copy: a file name

    private static readonly object BookLock = new();

    private string Folder => System.IO.Path.Combine(context.FilesDir!.AbsolutePath, ArtistPhotos.Folder);

    private string BookPath => System.IO.Path.Combine(Folder, BookName);

    public string PathFor(string artist) => System.IO.Path.Combine(Folder, ArtistPhotos.FileName(artist));

    /// <summary>The kept photo's path, or null when there is none.</summary>
    public string? Find(string artist)
    {
        var path = PathFor(artist);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Where the kept photo came from, or null with none.</summary>
    public ArtistPhotoSource? SourceOf(string artist) =>
        ReadBook().SourceOf(ArtistPhotos.FileName(artist), File.Exists(PathFor(artist)));

    /// <summary>Whether to look for this artist's photo now.</summary>
    public bool Due(string artist) =>
        ReadBook().Due(ArtistPhotos.FileName(artist), File.Exists(PathFor(artist)), DateTimeOffset.UtcNow);

    /// <summary>Copies the picked picture in as this artist's photo. Off the UI thread: it reads and encodes.</summary>
    public async Task<bool> SaveAsync(string artist, Android.Net.Uri picked)
    {
        try
        {
            var kept = await Task.Run(() =>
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
                return bitmap is not null && Keep(artist, bitmap, ArtistPhotoSource.Own);
            });
            if (kept)
            {
                ArtistPhotoSync.Request(context);
            }

            return kept;
        }
        catch (Exception e) when (e is IOException or Java.Lang.SecurityException or Java.Lang.OutOfMemoryError)
        {
            HeadLog.Warn("Music", "ARTIST PHOTO not kept: " + e.GetType().Name);
            return false;
        }
    }

    /// <summary>
    /// Looks for the artist's photo and keeps the first one found, or notes that none was, so the look is not repeated
    /// for a month. True when a photo was kept. Off the UI thread throughout; one line in the log, never the name.
    /// </summary>
    public async Task<bool> LookUpAsync(string artist)
    {
        try
        {
            return await Task.Run(async () =>
            {
                var token = await new TidalAccessTokenProvider(context).RefreshAsync(CancellationToken.None);
                var tidal = token.Status == TidalTokenPollStatus.Success ? token.AccessToken : null;
                var search = await new ArtistPhotoFinder(HeadHttp.Shared)
                    .FindAsync(artist, tidal, MusicLibrary.TidalCountryCode, Usable, CancellationToken.None);

                var kept = search is { Source: { } source, Bytes: { } bytes } && KeepFound(artist, bytes, source);
                if (!kept && search.Answered && SourceOf(artist) is null)
                {
                    Note(book => book.Missed(ArtistPhotos.FileName(artist), DateTimeOffset.UtcNow));
                }

                HeadLog.Info("Music", (kept ? "ARTIST PHOTO found" : "ARTIST PHOTO none") + " (" + string.Join(", ", search.Steps) + ")");
                if (kept)
                {
                    ArtistPhotoSync.Request(context);
                }

                return kept;
            });
        }
        catch (Exception e) when (e is IOException or Java.Lang.Exception or HttpRequestException)
        {
            HeadLog.Warn("Music", "ARTIST PHOTO look failed: " + e.GetType().Name);
            return false;
        }
    }

    /// <summary>A found picture is a photo only when it decodes and is large enough not to be a logo.</summary>
    private static bool Usable(byte[] bytes)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        return Math.Min(bounds.OutWidth, bounds.OutHeight) >= FoundShortSidePx;
    }

    private bool KeepFound(string artist, byte[] bytes, ArtistPhotoSource source)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        using var bitmap = BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, new BitmapFactory.Options
        {
            InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, KeptSidePx),
        });

        // The owner may have given their own while the look ran; theirs is never written over.
        return bitmap is not null && SourceOf(artist) is null && Keep(artist, bitmap, source);
    }

    private bool Keep(string artist, Bitmap bitmap, ArtistPhotoSource source)
    {
        Directory.CreateDirectory(Folder);
        var path = PathFor(artist);
        var writing = path + ".part";
        using (var file = File.Create(writing))
        {
            bitmap.Compress(Bitmap.CompressFormat.Jpeg!, 88, file);
        }

        File.Move(writing, path, overwrite: true);
        Note(book => book.Kept(ArtistPhotos.FileName(artist), source, DateTimeOffset.UtcNow, artist));
        CoverCache.Forget(path); // the old photo's decodings are stale now
        return true;
    }

    /// <summary>Every kept photo with where it came from, when, and an MD5 of its bytes, for the backup. A photo the
    /// book has no date for is dated by its file.</summary>
    public IReadOnlyList<PhotoCopy> Kept()
    {
        if (!Directory.Exists(Folder))
        {
            return [];
        }

        var book = ReadBook();
        var kept = new List<PhotoCopy>();
        foreach (var path in Directory.EnumerateFiles(Folder))
        {
            var file = System.IO.Path.GetFileName(path);
            if (!ArtistPhotoBackup.IsPhotoFile(file))
            {
                continue;
            }

            using var content = File.OpenRead(path);
            kept.Add(new PhotoCopy(
                file,
                book.SourceOf(file, hasFile: true) ?? ArtistPhotoSource.Own,
                book.KeptAt(file) ?? new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero),
                ArtistPhotoBackup.Md5(content)));
        }

        return kept;
    }

    public string? ArtistOf(string file) => ReadBook().ArtistOf(file);

    public Stream Open(string file) => File.OpenRead(System.IO.Path.Combine(Folder, file));

    /// <summary>Keeps a backup as the photo. Refused when the bytes won't decode, or when the owner's own photo has
    /// arrived since and a found one would write over it.</summary>
    public bool Restore(PhotoCopy copy, byte[] bytes, string? artist)
    {
        if (!ArtistPhotoBackup.IsPhotoFile(copy.File))
        {
            return false;
        }

        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        var path = System.IO.Path.Combine(Folder, copy.File);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0
            || (copy.Source != ArtistPhotoSource.Own
                && ReadBook().SourceOf(copy.File, File.Exists(path)) == ArtistPhotoSource.Own))
        {
            return false;
        }

        Directory.CreateDirectory(Folder);
        var writing = path + ".part";
        File.WriteAllBytes(writing, bytes);
        File.Move(writing, path, overwrite: true);
        Note(book => book.Kept(copy.File, copy.Source, copy.At, artist));
        CoverCache.Forget(path);
        return true;
    }

    private ArtistPhotoBook ReadBook()
    {
        lock (BookLock)
        {
            return File.Exists(BookPath) ? ArtistPhotoBook.Read(File.ReadAllText(BookPath)) : ArtistPhotoBook.Empty;
        }
    }

    private void Note(Func<ArtistPhotoBook, ArtistPhotoBook> change)
    {
        lock (BookLock)
        {
            var book = File.Exists(BookPath) ? ArtistPhotoBook.Read(File.ReadAllText(BookPath)) : ArtistPhotoBook.Empty;
            Directory.CreateDirectory(Folder);
            var writing = BookPath + ".part";
            File.WriteAllText(writing, change(book).Write());
            File.Move(writing, BookPath, overwrite: true);
        }
    }
}
