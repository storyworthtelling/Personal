using Codex.Infrastructure.Music;
using Score.Google;
using Storyworthtelling.Google.Android;
using Storyworthtelling.Voice;
using DriveFile = global::Google.Apis.Drive.v3.Data.File;
using DriveService = global::Google.Apis.Drive.v3.DriveService;

namespace Score;

/// <summary>A folder at the top of My Drive, made when it isn't there, over Score's own Google account (which holds the full
/// <c>drive</c> scope).</summary>
/// <param name="kind">What one file is, for a failure's words.</param>
internal sealed class MarkedDriveFolder(string folderName, string mimeType, string kind) : IMarkedFolder
{
    private const string Fields = "id,name,md5Checksum,appProperties"; // not copy: a Drive field mask

    private readonly DeviceAccountTokenProvider tokens = new();
    private DriveService? service;
    private string? folderId;

    public async Task<IReadOnlyList<MarkedFile>> ListAsync(CancellationToken cancellationToken)
    {
        var drive = await ServiceAsync();
        var folder = await FolderAsync(drive, cancellationToken);
        var files = await DrivePaging.ListFilesAsync(drive, DriveQuery.InFolder(folder), Fields, 200, cancellationToken);
        return [.. files.Select(file => new MarkedFile(file.Id, file.Name, file.AppProperties, file.Md5Checksum))];
    }

    public async Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken)
    {
        var drive = await ServiceAsync();
        using var stream = new MemoryStream();
        var progress = await drive.Files.Get(id).DownloadAsync(stream, cancellationToken);
        if (progress.Exception is not null)
        {
            throw new IOException($"Drive could not read {kind}.", progress.Exception);
        }

        return stream.ToArray();
    }

    public async Task CreateAsync(string name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken)
    {
        var drive = await ServiceAsync();
        var folder = await FolderAsync(drive, cancellationToken);
        var upload = drive.Files.Create(new DriveFile { Name = name, Parents = [folder], AppProperties = marks }, content, mimeType);
        upload.Fields = "id";
        Check(await upload.UploadAsync(cancellationToken));
    }

    public async Task ReplaceAsync(string id, string? name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken)
    {
        var drive = await ServiceAsync();
        var upload = drive.Files.Update(new DriveFile { Name = name, AppProperties = marks }, id, content, mimeType);
        upload.Fields = "id";
        Check(await upload.UploadAsync(cancellationToken));
    }

    private void Check(global::Google.Apis.Upload.IUploadProgress result)
    {
        if (result.Exception is not null)
        {
            throw new IOException($"Drive did not take {kind}.", result.Exception);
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
            DriveQuery.And(DriveQuery.InFolder("root"), DriveQuery.FoldersOnly, DriveQuery.NameIs(folderName)),
            "id",
            1,
            cancellationToken);
        if (found.Count > 0)
        {
            return folderId = found[0].Id;
        }

        var create = drive.Files.Create(new DriveFile
        {
            Name = folderName,
            MimeType = DriveQuery.FolderMimeType,
            Parents = ["root"],
        });
        create.Fields = "id";
        return folderId = (await create.ExecuteAsync(cancellationToken)).Id;
    }
}
