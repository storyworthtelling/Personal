namespace Codex.Domain.Music;

/// <summary>Whose fault a file that couldn't be read is.</summary>
public enum ScanFault
{
    /// <summary>Drive, the network or the sign-in: the file is asked for again next time, and enough in a row stop the run.</summary>
    Drives,

    /// <summary>The file itself won't read. Any number in a row says nothing about Drive.</summary>
    TheFiles,

    /// <summary>It could be either, so it is set down as the file's and still counts toward stopping the run.</summary>
    Unclear,
}

/// <summary>
/// What the scan remembers of a file it couldn't read. Without it every unreadable file came back to the front of every run,
/// and a library with sixteen of them stopped there each time and never finished.
/// </summary>
public sealed record FileTrouble(MusicFileVersion Version, int Tries, DateTimeOffset TriedAt)
{
    /// <summary>After this many tries a file is asked for only once a month.</summary>
    public const int SoonTries = 3;

    public static readonly TimeSpan Soon = TimeSpan.FromDays(1);
    public static readonly TimeSpan Later = TimeSpan.FromDays(30);

    /// <summary>Whether to try the file again: it has changed in Drive, or has been let be long enough.</summary>
    public bool IsDue(MusicFileVersion current, DateTimeOffset now) =>
        current != Version || now - TriedAt >= (Tries < SoonTries ? Soon : Later);

    public static FileTrouble Next(FileTrouble? before, MusicFileVersion version, DateTimeOffset now) =>
        new(version, before is not null && before.Version == version ? before.Tries + 1 : 1, now);

    /// <summary>Whose fault a failed read is, from what it threw and the status Drive refused it with, if any.</summary>
    public static ScanFault FaultOf(Exception thrown, int? status)
    {
        if (status is { } refused)
        {
            return refused is 404 or 416 ? ScanFault.TheFiles
                : refused is 401 or 408 or 429 or >= 500 ? ScanFault.Drives
                : ScanFault.Unclear; // a 403 is a file that may not be downloaded, or a quota
        }

        if (ScanBudget.IsWorthRetrying(thrown))
        {
            return ScanFault.Drives;
        }

        var fault = ScanFault.Unclear;
        for (var at = thrown; at is not null; at = at.InnerException)
        {
            if (at is IOException and not EndOfStreamException || at.GetType().Namespace?.StartsWith("Java", StringComparison.Ordinal) == true)
            {
                return ScanFault.Drives; // a connection dropped part-way, as Android says it
            }

            if (at.GetType().Namespace == "TagLib")
            {
                fault = ScanFault.TheFiles;
            }
        }

        return fault;
    }
}

/// <summary>
/// A long file's second look, for a song hidden after its end. It means decoding the whole file, so it is done apart from
/// reading the tags, one file at a time in what a run has left: an hour-long mix once held up every file behind it.
/// </summary>
public sealed record LongLook(string FileId, int Tries)
{
    /// <summary>One that has used up this many runs is let be.</summary>
    public const int MostTries = 3;

    /// <summary>The least a run must have left to begin one.</summary>
    public static readonly TimeSpan Needs = TimeSpan.FromMinutes(2);
}
