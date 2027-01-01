using System.Globalization;
using System.IO.Compression;
using System.Text;
using Foreword.Domain.Reading;

namespace Foreword.Infrastructure.Reading;

/// <summary>One book of the Bible's words, packed: a line each, with its chapter and verse.</summary>
internal static class WordFile
{
    public static byte[] Write(IEnumerable<SourceWord> words)
    {
        using var packed = new MemoryStream();
        using (var lines = new StreamWriter(new GZipStream(packed, CompressionLevel.Optimal), new UTF8Encoding(false)))
        {
            foreach (var (_, chapter, verse, word) in words)
            {
                lines.Write(string.Create(CultureInfo.InvariantCulture, $"{chapter}\t{verse}\t"));
                lines.Write(string.Join('\t', new[] { word.Text, word.Sound, word.English, word.Lemma, word.Grammar }.Select(Plain)));
                lines.Write('\n');
            }
        }

        return packed.ToArray();
    }

    /// <summary>A chapter's words by verse, in the order they stand.</summary>
    /// <exception cref="InvalidDataException">The file is damaged.</exception>
    public static Dictionary<int, IReadOnlyList<InterlinearWord>> Read(Stream file, int chapter)
    {
        var verses = new Dictionary<int, List<InterlinearWord>>();
        using var lines = new StreamReader(new GZipStream(file, CompressionMode.Decompress), Encoding.UTF8);
        while (lines.ReadLine() is { } line)
        {
            var parts = line.Split('\t');
            if (parts.Length != 7 || !int.TryParse(parts[0], CultureInfo.InvariantCulture, out var at) || !int.TryParse(parts[1], CultureInfo.InvariantCulture, out var verse))
            {
                throw new InvalidDataException("A book’s words couldn’t be read.");
            }

            if (at == chapter)
            {
                (verses.TryGetValue(verse, out var held) ? held : verses[verse] = []).Add(new InterlinearWord(parts[2], parts[3], parts[4], parts[5], parts[6]));
            }
        }

        return verses.ToDictionary(verse => verse.Key, verse => (IReadOnlyList<InterlinearWord>)verse.Value);
    }

    private static string Plain(string text) => text.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
}
