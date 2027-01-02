using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// Backs every kept artist photo up to a plain "Score artist photos" folder in My Drive and brings back what this phone
/// lacks (owner's ruling, Dec 2026; the rule is <see cref="ArtistPhotoBackup"/>). A pass runs once when Score opens
/// Music and again after each photo is kept; a request while one runs asks for one more after it, never two at once.
/// Best effort: without Google sign-in or on any failure the phone keeps its photos and says one line in the log.
/// </summary>
internal static class ArtistPhotoSync
{
    private const string JpegType = "image/jpeg"; // not copy: a MIME type

    private static readonly PassQueue Passes = new(PassAsync, TimeSpan.Zero);
    private static int opened;

    // The Music page to tell when a pass brought a photo back, held weakly so a page gone with its Activity is not kept.
    private static WeakReference<Action>? watcher;

    /// <summary>Names what to call, off the UI thread, when a pass brings a photo back; the latest page wins.</summary>
    public static void Watch(Action onRestored) => watcher = new WeakReference<Action>(onRestored);

    /// <summary>The first pass of the process; later calls do nothing.</summary>
    public static void OnOpen()
    {
        if (Interlocked.Exchange(ref opened, 1) == 0)
        {
            Request();
        }
    }

    public static void Request() => _ = Passes.Request();

    private static async Task PassAsync()
    {
        try
        {
            var outcome = await new ArtistPhotoBackupRun(
                    new ArtistPhotoFiles(global::Android.App.Application.Context),
                    new DriveFolder(new MarkedDriveFolder(new Storyworthtelling.Voice.DriveFolder(ArtistPhotoBackup.FolderName, ArtistPhotoBackup.FolderMark, NameIsOurs: true), JpegType, "an artist photo")))
                .RunAsync(CancellationToken.None);
            if (outcome.Failed > 0)
            {
                HeadLog.Warn("Music", outcome.Line());
            }
            else if (outcome.Uploaded > 0 || outcome.Restored > 0)
            {
                HeadLog.Info("Music", outcome.Line());
            }

            if (outcome.Restored > 0 && watcher?.TryGetTarget(out var onRestored) == true)
            {
                onRestored();
            }
        }
        catch (Exception e)
        {
            // Not signed in, offline or Drive refusing: the photos stay on the phone and the next pass tries again.
            HeadLog.Quiet("Music", "ARTIST PHOTOS backup failed", e);
        }
    }

    /// <summary>The photos' folder as the backup reads it.</summary>
    private sealed class DriveFolder(IMarkedFolder folder) : IArtistPhotoDrive
    {
        public async Task<IReadOnlyList<DriveArtistPhoto>> ListAsync(CancellationToken cancellationToken) =>
            [.. (await folder.ListAsync(cancellationToken))
                .Select(file => (file.Name, Backup: ArtistPhotoBackup.FromMarks(file.Id, file.Marks, file.Md5)))
                .Where(pair => pair.Backup is not null)
                .Select(pair => new DriveArtistPhoto(pair.Backup!, pair.Name))];

        public Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken) => folder.DownloadAsync(id, cancellationToken);

        public Task CreateAsync(string name, PhotoCopy copy, Stream content, CancellationToken cancellationToken) =>
            folder.CreateAsync(name, ArtistPhotoBackup.Marks(copy), content, cancellationToken);

        public Task ReplaceAsync(string id, PhotoCopy copy, Stream content, CancellationToken cancellationToken) =>
            folder.ReplaceAsync(id, null, ArtistPhotoBackup.Marks(copy), content, cancellationToken);
    }
}
