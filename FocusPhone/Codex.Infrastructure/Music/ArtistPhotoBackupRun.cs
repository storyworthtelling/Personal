using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>The phone's side of the artist photos: what is kept, and a backup brought back into it.</summary>
public interface IArtistPhotoShelf
{
    /// <summary>Every kept photo, with its MD5.</summary>
    IReadOnlyList<PhotoCopy> Kept();

    /// <summary>The artist a kept photo is of, where the book knows it.</summary>
    string? ArtistOf(string file);

    /// <summary>A kept photo's bytes.</summary>
    Stream Open(string file);

    /// <summary>Keeps a backup's bytes as the photo; false when they won't decode, or when the owner's own photo has
    /// arrived on the phone since and a found one would write over it.</summary>
    bool Restore(PhotoCopy copy, byte[] bytes, string? artist);
}

/// <summary>A backup as Drive lists it, with the file's name there.</summary>
public sealed record DriveArtistPhoto(DrivePhotoCopy Backup, string? Name);

/// <summary>The "Score artist photos" folder in Drive.</summary>
public interface IArtistPhotoDrive
{
    Task<IReadOnlyList<DriveArtistPhoto>> ListAsync(CancellationToken cancellationToken);

    Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken);

    Task CreateAsync(string name, PhotoCopy copy, Stream content, CancellationToken cancellationToken);

    Task ReplaceAsync(string id, PhotoCopy copy, Stream content, CancellationToken cancellationToken);
}

/// <summary>What one pass moved, counted; one log line, never a name.</summary>
public sealed record ArtistPhotoBackupOutcome(int Uploaded, int Restored, int Failed)
{
    public string Line() => $"ARTIST PHOTOS backup: {Uploaded} up, {Restored} back, {Failed} failed";
}

/// <summary>
/// One backup pass over the artist photos (<see cref="ArtistPhotoBackup"/>): list Drive, plan against what the phone
/// keeps, then send up, write over and bring back. A photo that fails is counted and the rest still go; the listing
/// failing throws, since nothing can be planned without it.
/// </summary>
public sealed class ArtistPhotoBackupRun(IArtistPhotoShelf shelf, IArtistPhotoDrive drive)
{
    public async Task<ArtistPhotoBackupOutcome> RunAsync(CancellationToken cancellationToken)
    {
        var listed = await drive.ListAsync(cancellationToken);
        var names = listed.ToDictionary(photo => photo.Backup.Id, photo => photo.Name, StringComparer.Ordinal);
        var plan = ArtistPhotoBackup.Plan(shelf.Kept(), listed.Select(photo => photo.Backup));

        int uploaded = 0, restored = 0, failed = 0;
        foreach (var copy in plan.Create)
        {
            if (await TryAsync(async () =>
                {
                    using var content = shelf.Open(copy.File);
                    await drive.CreateAsync(ArtistPhotoBackup.DriveName(shelf.ArtistOf(copy.File), copy.File), copy, content, cancellationToken);
                    return true;
                }))
                uploaded++;
            else
                failed++;
        }

        foreach (var backup in plan.Replace)
        {
            if (await TryAsync(async () =>
                {
                    using var content = shelf.Open(backup.Copy.File);
                    await drive.ReplaceAsync(backup.Id, backup.Copy, content, cancellationToken);
                    return true;
                }))
                uploaded++;
            else
                failed++;
        }

        foreach (var backup in plan.Restore)
        {
            if (await TryAsync(async () =>
                {
                    var bytes = await drive.DownloadAsync(backup.Id, cancellationToken);
                    names.TryGetValue(backup.Id, out var name);
                    return shelf.Restore(backup.Copy, bytes, ArtistPhotoBackup.ArtistFrom(name, backup.Copy.File));
                }))
                restored++;
            else
                failed++;
        }

        return new(uploaded, restored, failed);
    }

    // One photo's failure is counted where it happened; cancellation still ends the pass.
    private static async Task<bool> TryAsync(Func<Task<bool>> step)
    {
        try
        {
            return await step();
        }
        catch (Exception e) when (e is HttpRequestException or IOException or InvalidOperationException
            or global::Google.GoogleApiException)
        {
            return false;
        }
    }
}
