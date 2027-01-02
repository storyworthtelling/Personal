using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>A file in Drive that may be part of a Google Takeout export.</summary>
public sealed record TakeoutFile(string Id, string Name, long Size);

/// <summary>
/// Finds a YouTube Music library in the Takeout exports in Drive. An export comes as one zip or as many of two gigabytes,
/// full of the songs uploaded there, with the lists that matter in any of them. A zip says at its end what it holds and
/// where, so only that and the lists themselves are fetched.
/// </summary>
public static partial class TakeoutArchives
{
    private const int Together = 4;
    private const long LargestList = 32 * 1024 * 1024;

    /// <summary>The newest export that has a music library in it, or null when none has.</summary>
    /// <param name="files">Zips named as Takeout names them, and any of its lists somebody already took out of one.</param>
    /// <param name="open">Opens a file for reading anywhere in it.</param>
    public static YouTubeMusicExport? Newest(
        IReadOnlyList<TakeoutFile> files, Func<TakeoutFile, Stream> open, CancellationToken cancellationToken)
    {
        var exports = files
            .Select(file => (File: file, Stamp: Stamp().Match(file.Name)))
            .Where(file => file.Stamp.Success)
            .GroupBy(file => file.Stamp.Groups[1].Value, file => file.File)
            .OrderByDescending(export => export.Key, StringComparer.Ordinal);
        foreach (var export in exports)
        {
            if (Read([.. export], open, cancellationToken) is { IsEmpty: false } found)
            {
                return found;
            }
        }

        var loose = files.Where(file => YouTubeMusicExport.Wants(file.Name) && file.Size is > 0 and <= LargestList).ToList();
        var lists = loose.Select(file =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = open(file);
            return (file.Name, Text(stream));
        }).ToList();
        return YouTubeMusicExport.Read(lists) is { IsEmpty: false } taken ? taken : null;
    }

    private static YouTubeMusicExport Read(
        IReadOnlyList<TakeoutFile> zips, Func<TakeoutFile, Stream> open, CancellationToken cancellationToken)
    {
        var lists = new ConcurrentBag<(string, string)>();
        try
        {
            Parallel.ForEach(zips, new ParallelOptions { MaxDegreeOfParallelism = Together, CancellationToken = cancellationToken }, zip =>
            {
                using var stream = open(zip);
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
                foreach (var entry in archive.Entries.Where(entry => YouTubeMusicExport.Wants(entry.FullName) && entry.Length <= LargestList))
                {
                    using var list = entry.Open();
                    lists.Add((entry.FullName, Text(list)));
                }
            });
        }
        catch (AggregateException failures)
        {
            // Part of an export would pass for all of it, so a zip that can't be read stops the whole.
            throw failures.Flatten().InnerExceptions[0];
        }

        return YouTubeMusicExport.Read(lists);
    }

    private static string Text(Stream stream)
    {
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // takeout-20300506T070809Z-1-003.zip
    [GeneratedRegex(@"^takeout-(\d{8}T\d{6}Z)\b.*\.zip\z", RegexOptions.IgnoreCase)]
    private static partial Regex Stamp();
}
