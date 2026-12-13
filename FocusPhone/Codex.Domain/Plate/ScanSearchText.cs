using System.Text;

namespace Codex.Domain.Plate;

/// <summary>
/// The words read off a scan's pages, sent to Drive as the file's indexable text (<c>contentHints.indexableText</c>)
/// so a Drive search finds the scan by what is written on it (Phase 2, release 1).
/// </summary>
public static class ScanSearchText
{
    /// <summary>Drive takes at most 128 KB of indexable text; this leaves room for its encoding.</summary>
    public const int MaxBytes = 120_000;

    /// <summary>The pages' words in order, blank pages left out, cut to <see cref="MaxBytes"/>; null when nothing was read.</summary>
    public static string? Join(IEnumerable<string?> pages)
    {
        var text = string.Join("\n\n", pages.Select(p => p?.Trim()).Where(p => !string.IsNullOrEmpty(p)));
        if (text.Length == 0)
        {
            return null;
        }

        if (Encoding.UTF8.GetByteCount(text) <= MaxBytes)
        {
            return text;
        }

        // Walk forward until the next character would pass the limit, keeping a surrogate pair whole.
        var bytes = 0;
        var end = 0;
        while (end < text.Length)
        {
            var width = char.IsHighSurrogate(text[end]) && end + 1 < text.Length ? 2 : 1;
            var size = Encoding.UTF8.GetByteCount(text.AsSpan(end, width));
            if (bytes + size > MaxBytes)
            {
                break;
            }
            bytes += size;
            end += width;
        }
        return text[..end];
    }
}
