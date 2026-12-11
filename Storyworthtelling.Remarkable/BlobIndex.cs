using System.Security.Cryptography;
using System.Text;

namespace Storyworthtelling.Remarkable;

/// <summary>One line of an index: the blob's hash, its kind, its name (a document id, or a file inside a document), and its sizes.</summary>
public sealed record IndexEntry(string Hash, string Type, string Id, long Subfiles, long Size);

/// <summary>
/// An index of the reMarkable sync cloud: the root lists every document, and each document lists its own files. Read from the
/// published sync format (schema 3, and 4 with its header line); written back the way it was read, since a cloud that finds
/// an index it did not expect refuses the whole root. A blob is named by the hash of its entries' hashes, sorted by name.
/// </summary>
public sealed class BlobIndex
{
    public BlobIndex(int schema, IEnumerable<IndexEntry> entries)
    {
        Schema = schema;
        Entries = entries.OrderBy(entry => entry.Id, StringComparer.Ordinal).ToList();
    }

    public int Schema { get; }

    public IReadOnlyList<IndexEntry> Entries { get; }

    /// <summary>Null when the text is not an index this reads (an unknown schema, a line of the wrong shape, a hash that is not hex).</summary>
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

        var entries = new List<IndexEntry>();
        foreach (var line in lines.Skip(1))
        {
            var fields = line.Split(':');
            if (fields.Length == 4 && fields[1] == ".")
            {
                continue;
            }

            if (fields.Length != 5 || fields[0].Length != 64 || !fields[0].All(Uri.IsHexDigit)
                || !long.TryParse(fields[3], out var subfiles) || !long.TryParse(fields[4], out var size))
            {
                return null;
            }

            entries.Add(new IndexEntry(fields[0].ToLowerInvariant(), fields[1], fields[2], subfiles, size));
        }

        return new BlobIndex(schema, entries);
    }

    public string Serialize()
    {
        var text = new StringBuilder().Append(Schema).Append('\n');
        if (Schema >= 4)
        {
            text.Append("0:.:").Append(Entries.Count).Append(':').Append(Entries.Sum(entry => entry.Size)).Append('\n');
        }

        foreach (var entry in Entries)
        {
            text.Append(entry.Hash).Append(':').Append(entry.Type).Append(':').Append(entry.Id).Append(':').Append(entry.Subfiles).Append(':').Append(entry.Size).Append('\n');
        }

        return text.ToString();
    }

    /// <summary>The index's own name in the cloud: SHA-256 over the entries' raw hashes, in the order of their names.</summary>
    public string Hash()
    {
        using var sha = SHA256.Create();
        foreach (var entry in Entries)
        {
            var raw = Convert.FromHexString(entry.Hash);
            sha.TransformBlock(raw, 0, raw.Length, null, 0);
        }

        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    public BlobIndex Replacing(string id, IndexEntry replacement) =>
        new(Schema, Entries.Select(entry => entry.Id == id ? replacement : entry));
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
