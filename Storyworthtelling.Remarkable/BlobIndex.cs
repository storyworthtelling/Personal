using System.Security.Cryptography;
using System.Text;

namespace Storyworthtelling.Remarkable;

/// <summary>One line of an index: the blob's hash, its kind, its name (a document id, or a file inside a document), and its sizes.</summary>
public sealed record IndexEntry(string Hash, string Type, string Id, long Subfiles, long Size);

/// <summary>
/// An index of the reMarkable sync cloud: the root lists every document, and each document lists its own files. Read in the
/// published format's schema 3 or 4 (4 adds a header line). Written the one way the cloud takes each kind, which is what the
/// maintained rmapi client does: a root in schema 4, named by the SHA-256 of its text; a document's in schema 3, named by the
/// SHA-256 of its entries' hashes; both sorted by name, since the cloud refuses a root that is not.
/// </summary>
public sealed class BlobIndex(IEnumerable<IndexEntry> entries, int schema = 3)
{
    /// <summary>The schema it was read in, for the log.</summary>
    public int Schema { get; } = schema;

    public IReadOnlyList<IndexEntry> Entries { get; } = entries.OrderBy(entry => entry.Id, StringComparer.Ordinal).ToList();

    /// <summary>
    /// Null when the text is not an index this reads: an unknown schema, a line of the wrong shape, a hash that is not hex, or
    /// fewer entries than its header counts (writing a cut-off root back would drop documents from the account).
    /// </summary>
    public static BlobIndex? TryParse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!int.TryParse(lines[0], out var schema) || schema is not (3 or 4))
        {
            return null;
        }

        var counted = (long?)null;
        if (schema == 4)
        {
            // 0:<owner>:<entries>:<size>, the owner being "." for the root and the document's id for a document.
            var header = lines.Length > 1 ? lines[1].Split(':') : [];
            if (header.Length != 4 || !long.TryParse(header[2], out var count))
            {
                return null;
            }

            counted = count;
        }

        var entries = new List<IndexEntry>();
        foreach (var line in lines.Skip(schema == 4 ? 2 : 1))
        {
            var fields = line.Split(':');
            if (fields.Length != 5 || fields[0].Length != 64 || !fields[0].All(Uri.IsHexDigit)
                || !long.TryParse(fields[3], out var subfiles) || !long.TryParse(fields[4], out var size))
            {
                return null;
            }

            entries.Add(new IndexEntry(fields[0].ToLowerInvariant(), fields[1], fields[2], subfiles, size));
        }

        return counted is { } expected && expected != entries.Count ? null : new BlobIndex(entries, schema);
    }

    public string RootText() =>
        $"4\n0:.:{Entries.Count}:{Entries.Sum(entry => entry.Size)}\n" + Lines(Entries.Select(entry => entry with { Type = "0" }));

    public string RootHash() => Hex(SHA256.HashData(Encoding.UTF8.GetBytes(RootText())));

    public string DocumentText() => "3\n" + Lines(Entries);

    public string DocumentHash() => Hex(SHA256.HashData(Entries.SelectMany(entry => Convert.FromHexString(entry.Hash)).ToArray()));

    public BlobIndex Replacing(string id, IndexEntry replacement) =>
        new(Entries.Select(entry => entry.Id == id ? replacement : entry), Schema);

    private static string Lines(IEnumerable<IndexEntry> entries) =>
        string.Concat(entries.Select(entry => $"{entry.Hash}:{entry.Type}:{entry.Id}:{entry.Subfiles}:{entry.Size}\n"));

    private static string Hex(byte[] hash) => Convert.ToHexString(hash).ToLowerInvariant();
}

/// <summary>CRC-32C (Castagnoli), which the cloud's blob store checks an upload against.</summary>
public static class Crc32C
{
    private static readonly uint[] Table = Build();

    public static string Base64(byte[] data)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var value in data)
        {
            crc = Table[(crc ^ value) & 0xFF] ^ (crc >> 8);
        }

        crc ^= 0xFFFFFFFFu;
        return Convert.ToBase64String([(byte)(crc >> 24), (byte)(crc >> 16), (byte)(crc >> 8), (byte)crc]);
    }

    private static uint[] Build()
    {
        var table = new uint[256];
        for (uint index = 0; index < 256; index++)
        {
            var value = index;
            for (var bit = 0; bit < 8; bit++)
            {
                value = (value & 1) != 0 ? (value >> 1) ^ 0x82F63B78u : value >> 1;
            }

            table[index] = value;
        }

        return table;
    }
}
