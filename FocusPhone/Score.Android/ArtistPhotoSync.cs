using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Score.Google;
using Storyworthtelling.Google.Android;
using Storyworthtelling.Voice;
using DriveFile = global::Google.Apis.Drive.v3.Data.File;
using DriveService = global::Google.Apis.Drive.v3.DriveService;

namespace Score;

/// <summary>
/// Backs every kept artist photo up to a plain "Score artist photos" folder in My Drive and brings back what this phone
/// lacks (owner's ruling, Dec 2026; the rule is <see cref="ArtistPhotoBackup"/>). A pass runs once when Score opens
/// Music and again after each photo is kept; a request while one runs asks for one more after it, never two at once.
/// Best effort: without Google sign-in or on any failure the phone keeps its photos and says one line in the log.
/// </summary>
internal static class ArtistPhotoSync
{
    private static readonly object Gate = new();
    private static bool running;
    private static bool again;
    private static bool openedThisProcess;

    // The Music page to tell when a pass brought a photo back, held weakly so a page gone with its Activity is not kept.
    private static WeakReference<Action>? watcher;

    /// <summary>Names what to call, off the UI thread, when a pass brings a photo back; the latest page wins.</summary>
    public static void Watch(Action onRestored) => watcher = new WeakReference<Action>(onRestored);

    /// <summary>The first pass of the process; later calls do nothing.</summary>
    public static void OnOpen(Context context)
    {
        lock (Gate)
        {
            if (openedThisProcess)
            {
                return;
            }

            openedThisProcess = true;
        }

        Request(context);
    }

    public static void Request(Context context)
    {
        lock (Gate)
        {
            if (running)
            {
                again = true;
                return;
            }

            running = true;
        }

        var app = context.ApplicationContext ?? context;
        _ = Task.Run(() => PassesAsync(app));
    }

    private static async Task PassesAsync(Context context)
    {
        while (true)
        {
            await PassAsync(context);
            lock (Gate)
            {
                if (!again)
                {
                    running = false;
                    return;
                }

                again = false;
            }
        }
    }

    private static async Task PassAsync(Context context)
    {
        try
        {
            var outcome = await new ArtistPhotoBackupRun(
                    new ArtistPhotoFiles(context), new DriveFolder(new DeviceAccountTokenProvider()))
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

    /// <summary>The folder in Drive, over Score's own Google account (which holds the full <c>drive</c> scope).</summary>
    private sealed class DriveFolder(DeviceAccountTokenProvider tokens) : IArtistPhotoDrive
    {
        private const string JpegType = "image/jpeg"; // not copy: a MIME type
        private const string Fields = "id,name,md5Checksum,appProperties"; // not copy: a Drive field mask

        private DriveService? service;
        private string? folderId;

        public async Task<IReadOnlyList<DriveArtistPhoto>> ListAsync(CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            var folder = await FolderAsync(drive, cancellationToken);
            var files = await DrivePaging.ListFilesAsync(drive, DriveQuery.InFolder(folder), Fields, 200, cancellationToken);
            return [.. files
                .Select(file => (File: file, Backup: ArtistPhotoBackup.FromMarks(file.Id, file.AppProperties, file.Md5Checksum)))
                .Where(pair => pair.Backup is not null)
                .Select(pair => new DriveArtistPhoto(pair.Backup!, pair.File.Name))];
        }

        public async Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            using var stream = new MemoryStream();
            var progress = await drive.Files.Get(id).DownloadAsync(stream, cancellationToken);
            if (progress.Exception is not null)
            {
                throw new IOException("Drive could not read an artist photo.", progress.Exception);
            }

            return stream.ToArray();
        }

        public async Task CreateAsync(string name, PhotoCopy copy, Stream content, CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            var folder = await FolderAsync(drive, cancellationToken);
            var upload = drive.Files.Create(
                new DriveFile { Name = name, Parents = [folder], AppProperties = ArtistPhotoBackup.Marks(copy) },
                content,
                JpegType);
            upload.Fields = "id";
            var result = await upload.UploadAsync(cancellationToken);
            if (result.Exception is not null)
            {
                throw new IOException("Drive did not take an artist photo.", result.Exception);
            }
        }

        public async Task ReplaceAsync(string id, PhotoCopy copy, Stream content, CancellationToken cancellationToken)
        {
            var drive = await ServiceAsync();
            var upload = drive.Files.Update(new DriveFile { AppProperties = ArtistPhotoBackup.Marks(copy) }, id, content, JpegType);
            upload.Fields = "id";
            var result = await upload.UploadAsync(cancellationToken);
            if (result.Exception is not null)
            {
                throw new IOException("Drive did not take an artist photo.", result.Exception);
            }
        }

        private async Task<DriveService> ServiceAsync() =>
            service ??= GoogleDrive.Service(await tokens.GetAccessToken(), "Score");

        private async Task<string> FolderAsync(DriveService drive, CancellationToken cancellationToken)
        {
            if (folderId is not null)
            {
                return folderId;
            }

            var found = await DrivePaging.ListFilesAsync(
                drive,
                DriveQuery.And(DriveQuery.InFolder("root"), DriveQuery.FoldersOnly, DriveQuery.NameIs(ArtistPhotoBackup.FolderName)),
                "id",
                1,
                cancellationToken);
            if (found.Count > 0)
            {
                return folderId = found[0].Id;
            }

            var create = drive.Files.Create(new DriveFile
            {
                Name = ArtistPhotoBackup.FolderName,
                MimeType = DriveQuery.FolderMimeType,
                Parents = ["root"],
            });
            create.Fields = "id";
            return folderId = (await create.ExecuteAsync(cancellationToken)).Id;
        }
    }
}
