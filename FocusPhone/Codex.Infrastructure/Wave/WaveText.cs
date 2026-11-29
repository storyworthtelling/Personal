using System.Text;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// A tag or a name as the wire carries it (P14 C2): one line, without control characters or half a surrogate pair, its
/// runs of space made one, trimmed, and cut to the wire's limit without splitting a character. Blank stays blank, so the
/// wrist says its own words for a missing tag.
/// </summary>
internal static class WaveText
{
    public static string Line(string? text, int longest)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var kept = new StringBuilder(text.Length);
        var space = false;
        for (var index = 0; index < text.Length; index++)
        {
            var character = text[index];
            if (char.IsWhiteSpace(character))
            {
                space = kept.Length > 0;
                continue;
            }
            if (char.IsControl(character) || (char.IsSurrogate(character) && !Pair(text, index)))
            {
                continue;
            }
            if (space)
            {
                kept.Append(' ');
                space = false;
            }
            kept.Append(character);
            if (char.IsHighSurrogate(character))
            {
                kept.Append(text[++index]);
            }
        }
        return Cut(kept.ToString(), longest);
    }

    // A high surrogate followed by its low one.
    private static bool Pair(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]);

    private static string Cut(string line, int longest)
    {
        if (line.Length <= longest)
        {
            return line;
        }
        var cut = char.IsHighSurrogate(line[longest - 1]) ? longest - 1 : longest;
        return line[..cut].TrimEnd();
    }
}
