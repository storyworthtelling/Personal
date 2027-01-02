using System.Globalization;
using System.Security.Cryptography;

namespace Codex.Domain.Music;

/// <summary>One kept artist photo, on the phone or in Drive: its file name, where it came from, when it was kept, and
/// an MD5 of its bytes (Drive's own <c>md5Checksum</c>, so the two sides compare without a download).</summary>
public sealed record PhotoCopy(string File, ArtistPhotoSource Source, DateTimeOffset At, string Md5);

/// <summary>A photo's backup in Drive, by its Drive id.</summary>
public sealed record DrivePhotoCopy(string Id, PhotoCopy Copy);

/// <summary>What one backup pass moves: photos to send up, backups to write over, and backups to bring back.</summary>
public sealed record ArtistPhotoBackupPlan(
    IReadOnlyList<PhotoCopy> Create,
    IReadOnlyList<DrivePhotoCopy> Replace,
    IReadOnlyList<DrivePhotoCopy> Restore)
{
    public bool IsEmpty => Create.Count == 0 && Replace.Count == 0 && Restore.Count == 0;
}

/// <summary>
/// The artist photos' backup (owner's ruling, Dec 2026): every kept photo, the owner's own and the ones found for them,
/// is a JPEG in a plain "Score artist photos" folder in My Drive named after the artist, carrying its file name, source
/// and date as app properties (<see cref="Marks"/>), and a phone without one gets it back.
///
/// <para>The rule between the two copies of one artist: the same bytes move nothing; the owner's own photo beats a
/// found one whichever side and date it is on (after a reset Score may find one before the restore has run); between
/// two of a kind, the newer wins. A missed look is never backed up: looking again costs nothing. A photo removed on one
/// side is brought back from the other, since Score never removes one.</para>
/// </summary>
public static class ArtistPhotoBackup
{
    /// <summary>The folder in My Drive the photos go into.</summary>
    public const string FolderName = "Score artist photos";

    /// <summary>What the folder is known by once the owner has moved or renamed it. Frozen.</summary>
    public const string FolderMark = "score.artist-photos"; // not copy: a Drive property

    // not copy: app property keys on the Drive file
    public const string FileKey = "scoreArtistPhoto";
    public const string SourceKey = "scoreArtistPhotoSource";
    public const string AtKey = "scoreArtistPhotoAt";

    private const string Extension = ".jpg"; // not copy: a file extension

    public static ArtistPhotoBackupPlan Plan(IEnumerable<PhotoCopy> local, IEnumerable<DrivePhotoCopy> drive)
    {
        var backups = drive
            .GroupBy(backup => backup.Copy.File, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.MaxBy(backup => backup.Copy.At)!, StringComparer.Ordinal);

        var create = new List<PhotoCopy>();
        var replace = new List<DrivePhotoCopy>();
        var restore = new List<DrivePhotoCopy>();
        var onPhone = new HashSet<string>(StringComparer.Ordinal);
        foreach (var photo in local)
        {
            onPhone.Add(photo.File);
            if (!backups.TryGetValue(photo.File, out var backup))
            {
                create.Add(photo);
            }
            else if (!string.Equals(photo.Md5, backup.Copy.Md5, StringComparison.OrdinalIgnoreCase))
            {
                if (PhoneWins(photo, backup.Copy))
                {
                    replace.Add(backup with { Copy = photo });
                }
                else
                {
                    restore.Add(backup);
                }
            }
        }

        restore.AddRange(backups.Values.Where(backup => !onPhone.Contains(backup.Copy.File)));
        return new(create, replace, restore);
    }

    /// <summary>The Drive file's name: the artist's, where the book knows it, else the photo's own file name.</summary>
    public static string DriveName(string? artist, string file)
    {
        var name = artist?.Trim().Replace('/', '-').Replace('\\', '-');
        return string.IsNullOrEmpty(name) ? file : name + Extension;
    }

    /// <summary>The artist named by a backup's Drive name, or null when it carries only the file name.</summary>
    public static string? ArtistFrom(string? driveName, string file) =>
        driveName is null || driveName == file || !driveName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
            ? null
            : driveName[..^Extension.Length];

    /// <summary>The app properties a backup carries.</summary>
    public static IDictionary<string, string> Marks(PhotoCopy copy) => new Dictionary<string, string>
    {
        [FileKey] = copy.File,
        [SourceKey] = copy.Source.ToString(),
        [AtKey] = copy.At.ToString("o", CultureInfo.InvariantCulture),
    };

    /// <summary>A Drive file read back as a backup, or null when it is not one of ours (or names a file outside the
    /// photos' folder). A source or date that won't read keeps the photo as one found long ago, so anything newer wins.</summary>
    public static DrivePhotoCopy? FromMarks(string id, IDictionary<string, string>? marks, string? md5)
    {
        if (marks is null || !marks.TryGetValue(FileKey, out var file) || !IsPhotoFile(file))
        {
            return null;
        }

        var source = marks.TryGetValue(SourceKey, out var word) && Enum.TryParse<ArtistPhotoSource>(word, out var read)
            ? read
            : ArtistPhotoSource.ArtistSite;
        var at = marks.TryGetValue(AtKey, out var stamp)
            && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
            ? when
            : DateTimeOffset.MinValue;
        return new(id, new PhotoCopy(file, source, at, md5 ?? ""));
    }

    /// <summary>The MD5 of a photo's bytes, in Drive's lower-case hex.</summary>
    public static string Md5(byte[] bytes) => Convert.ToHexStringLower(MD5.HashData(bytes));

    /// <summary>The MD5 of a stream's bytes, read to its end.</summary>
    public static string Md5(Stream content) => Convert.ToHexStringLower(MD5.HashData(content));

    /// <summary>Whether a name is one Score writes into the photos' folder, and nothing that could reach outside it.</summary>
    public static bool IsPhotoFile(string? file) =>
        file is { Length: > 0 }
        && file.EndsWith(Extension, StringComparison.Ordinal)
        && file.IndexOfAny(['/', '\\']) < 0
        && !file.StartsWith('.');

    private static bool PhoneWins(PhotoCopy phone, PhotoCopy drive) =>
        (phone.Source == ArtistPhotoSource.Own) != (drive.Source == ArtistPhotoSource.Own)
            ? phone.Source == ArtistPhotoSource.Own
            : phone.At >= drive.At;
}
