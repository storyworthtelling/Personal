using Codex.Ui.Voice;
using Storyworthtelling.Google.Android;
using Storyworthtelling.Voice;
using File = System.IO.File;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace Plate;

/// <summary>A PDF in Drive that could be a book.</summary>
internal sealed record DrivePdf(string Id, string Name, DateTimeOffset Changed, long Size);

/// <summary>
/// Plate's end of Drive for scans (Phase 2, release 1): every scan goes into a Scans folder in My Drive, with the words
/// read off its pages as the file's indexable text, so a Drive search finds it by what is written on it.
///
/// <para>It used to be a share to the Drive app, which could never say whether the scan arrived and could carry no
/// page text. Plate's Google account already holds the full <c>drive</c> scope (<see cref="VoiceGoogleAccount"/>), so
/// no new consent is asked for. Each upload carries the scan's own id as an app property and is looked for first, so
/// a retry after an answer that never came back finds the copy that landed rather than making a second.</para>
/// </summary>
public sealed class PlateDrive(VoiceGoogleAccount account)
{
    /// <summary>The folder at the top of My Drive every scan goes into.</summary>
    public const string FolderName = "Scans";

    // not copy: an app property key on the Drive file
    private const string ScanKey = "plateScan";

    /// <summary>Uploads the scan unless a copy carrying its id is already there. Throws on any failure.</summary>
    public async Task UploadAsync(
        string scanId, string fileName, Stream pdf, string? searchText, CancellationToken cancellationToken)
    {
        using var service = GoogleDrive.Service(await account.GetAccessToken(), "Plate");

        var already = service.Files.List();
        already.Q = DriveQuery.And(DriveQuery.AppPropertyIs(ScanKey, scanId), "trashed=false");
        already.Fields = "files(id)";
        already.PageSize = 1;
        if ((await already.ExecuteAsync(cancellationToken)).Files is { Count: > 0 })
        {
            return;
        }

        var folderId = await FolderAsync(service, cancellationToken);
        var file = new DriveFile
        {
            Name = fileName,
            Parents = [folderId],
            AppProperties = new Dictionary<string, string> { [ScanKey] = scanId },
        };
        if (searchText is not null)
        {
            file.ContentHints = new DriveFile.ContentHintsData { IndexableText = searchText };
        }

        var upload = service.Files.Create(file, pdf, "application/pdf");
        upload.Fields = "id";
        var result = await upload.UploadAsync(cancellationToken);
        if (result.Exception is not null)
        {
            throw result.Exception;
        }
    }

    private const string Pdf = "application/pdf";

    /// <summary>The newest PDFs in Drive, or the newest with this in their name.</summary>
    internal async Task<IReadOnlyList<DrivePdf>> NewestPdfsAsync(string name, CancellationToken cancellationToken)
    {
        const int Most = 60;
        using var service = GoogleDrive.Service(await account.GetAccessToken(), "Plate");
        var list = service.Files.List();
        list.Q = name.Length > 0
            ? DriveQuery.And(DriveQuery.MimeTypeIs(Pdf), DriveQuery.NameContains(name), "trashed=false")
            : DriveQuery.And(DriveQuery.MimeTypeIs(Pdf), "trashed=false");
        list.OrderBy = "modifiedTime desc";
        list.Fields = "files(id,name,modifiedTime,size)";
        list.PageSize = Most;
        return [.. ((await list.ExecuteAsync(cancellationToken)).Files ?? [])
            .Select(file => new DrivePdf(file.Id, file.Name, file.ModifiedTimeDateTimeOffset ?? default, file.Size ?? 0))];
    }

    /// <summary>Brings a file down. What is there is only ever the whole of it.</summary>
    public async Task DownloadAsync(string id, string to, CancellationToken cancellationToken)
    {
        using var service = GoogleDrive.Service(await account.GetAccessToken(), "Plate");
        var part = to + ".part"; // not copy: a file ending
        await using (var into = File.Create(part))
        {
            var result = await service.Files.Get(id).DownloadAsync(into, cancellationToken);
            if (result.Exception is not null)
            {
                throw result.Exception;
            }
            if (result.Status != Google.Apis.Download.DownloadStatus.Completed)
            {
                throw new IOException("Drive stopped sending the scan.");
            }
        }
        File.Move(part, to, overwrite: true);
    }

    private static async Task<string> FolderAsync(Google.Apis.Drive.v3.DriveService service, CancellationToken cancellationToken)
    {
        var list = service.Files.List();
        list.Q = DriveQuery.And(DriveQuery.InFolder("root"), DriveQuery.FoldersOnly, DriveQuery.NameIs(FolderName));
        list.Fields = "files(id)";
        list.PageSize = 1;
        var existing = await list.ExecuteAsync(cancellationToken);
        if (existing.Files is { Count: > 0 })
        {
            return existing.Files[0].Id;
        }

        var create = service.Files.Create(new DriveFile
        {
            Name = FolderName,
            MimeType = DriveQuery.FolderMimeType,
            Parents = ["root"],
        });
        create.Fields = "id";
        return (await create.ExecuteAsync(cancellationToken)).Id;
    }
}
