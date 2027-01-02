using System.Globalization;
using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>One song's chart, on the phone or in Drive.</summary>
/// <param name="Md5">Of its text (Drive's own <c>md5Checksum</c>, so the two sides compare without a download).</param>
/// <param name="Corrected">Whether the owner has put a chord right in it.</param>
public sealed record ChartCopy(string SongId, DateTimeOffset At, string Md5, bool Corrected);

/// <summary>A chart on the phone, and the MD5 of the copy the phone and Drive last agreed on, or null before they have.</summary>
public sealed record KeptChart(ChartCopy Copy, string? Backed);

/// <summary>A chart's file in Drive, by its Drive id.</summary>
public sealed record DriveChart(string Id, ChartCopy Copy);

/// <summary>What one pass moves, and the charts both sides already hold alike.</summary>
public sealed record ChartBackupPlan(
    IReadOnlyList<KeptChart> Create,
    IReadOnlyList<DriveChart> Replace,
    IReadOnlyList<RestoredChart> Restore,
    IReadOnlyList<ChartCopy> Settled);

/// <summary>A backup to bring down, and the MD5 of the phone's chart it takes the place of, if it has one.</summary>
public sealed record RestoredChart(string Id, ChartCopy Copy, string? InPlaceOf);

/// <summary>
/// The charts' backup (owner's ruling, Dec 2026): one small file of notes and chords a song, in a plain "Score charts" folder
/// in My Drive, named for the song. A streamed song's chart cost somebody a whole listen, and an owner's corrections can't be
/// worked out again, so a phone without one gets it back.
///
/// <para>Where the two copies differ, the side that changed since they last agreed wins. Where they never have (a song charted
/// again after a reset, before its old chart came back), the one the owner put right does, and then the newer. Score never
/// removes a chart, so one missing on either side is brought across.</para>
/// </summary>
public static class ChartBackup
{
    /// <summary>The folder in My Drive.</summary>
    public const string FolderName = "Score charts";

    /// <summary>What the folder is known by once the owner has moved or renamed it. Frozen.</summary>
    public const string FolderMark = "score.charts"; // not copy: a Drive property

    // not copy: app property keys on the Drive file
    public const string SongKey = "scoreChart";
    public const string AtKey = "scoreChartAt";
    public const string CorrectedKey = "scoreChartCorrected";

    private const string Extension = ".json"; // not copy: a file extension

    public static ChartBackupPlan Plan(IEnumerable<KeptChart> phone, IEnumerable<DriveChart> drive)
    {
        var backups = drive
            .GroupBy(chart => chart.Copy.SongId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.MaxBy(chart => chart.Copy.At)!, StringComparer.Ordinal);

        var create = new List<KeptChart>();
        var replace = new List<DriveChart>();
        var restore = new List<RestoredChart>();
        var settled = new List<ChartCopy>();
        foreach (var kept in phone)
        {
            if (!backups.Remove(kept.Copy.SongId, out var backup))
            {
                create.Add(kept);
            }
            else if (Same(kept.Copy.Md5, backup.Copy.Md5))
            {
                if (!Same(kept.Backed, kept.Copy.Md5))
                {
                    settled.Add(kept.Copy);
                }
            }
            else if (PhoneWins(kept, backup.Copy))
            {
                replace.Add(backup with { Copy = kept.Copy });
            }
            else
            {
                restore.Add(new(backup.Id, backup.Copy, kept.Copy.Md5));
            }
        }

        restore.AddRange(backups.Values.Select(backup => new RestoredChart(backup.Id, backup.Copy, null)));
        return new(create, replace, restore, settled);
    }

    /// <summary>The Drive file's name: the song's, where the phone knows it, else its id.</summary>
    public static string DriveName(string? song, string id) =>
        (string.IsNullOrWhiteSpace(song) ? id : song.Trim()).Replace('/', '-').Replace('\\', '-') + Extension;

    /// <summary>The song named by a file in Drive, or null when it carries only the id.</summary>
    public static string? NameFrom(string? driveName, string id) =>
        driveName is null || driveName == DriveName(null, id) || !driveName.EndsWith(Extension, StringComparison.OrdinalIgnoreCase)
            ? null
            : driveName[..^Extension.Length];

    /// <summary>The app properties a backup carries.</summary>
    public static IDictionary<string, string> Marks(ChartCopy copy) => new Dictionary<string, string>
    {
        [SongKey] = copy.SongId,
        [AtKey] = copy.At.ToString("o", CultureInfo.InvariantCulture),
        [CorrectedKey] = copy.Corrected ? "yes" : "no", // not copy: a stored value
    };

    /// <summary>A Drive file read back as a chart's backup, or null when it isn't one.</summary>
    public static DriveChart? FromMarks(string id, IDictionary<string, string>? marks, string? md5)
    {
        if (marks is null || !marks.TryGetValue(SongKey, out var song) || song.Length == 0)
        {
            return null;
        }

        var at = marks.TryGetValue(AtKey, out var stamp)
            && DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when)
            ? when
            : DateTimeOffset.MinValue;
        return new(id, new ChartCopy(song, at, md5 ?? "", marks.TryGetValue(CorrectedKey, out var corrected) && corrected == "yes"));
    }

    /// <summary>The MD5 of a chart's text, in Drive's lower-case hex.</summary>
    public static string Md5(byte[] text) => ArtistPhotoBackup.Md5(text);

    private static bool Same(string? one, string? other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private static bool PhoneWins(KeptChart phone, ChartCopy drive) =>
        Same(phone.Backed, drive.Md5)
        || (!Same(phone.Backed, phone.Copy.Md5)
            && (phone.Copy.Corrected == drive.Corrected ? phone.Copy.At >= drive.At : phone.Copy.Corrected));
}
