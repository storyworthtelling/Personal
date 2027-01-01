using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>Reads the mark a note opens with: raised, as in <c>¹ The log</c>, or set level, as in <c>12. Ledger, folio 88</c>.</summary>
public static partial class NoteMark
{
    private const int MissedAtMost = 10;
    private const int LongestNumber = 3;

    /// <summary>The line's mark and the rest of its words, or null when the line only carries a note on.</summary>
    /// <param name="last">The mark of the note before it. A level number only opens a note when it is the next one, since a
    /// line of a note can start with any number.</param>
    /// <param name="opening">Whether it may open the notes of a page, where the one before it may have been missed.</param>
    public static (string Mark, ReadLine Line)? Read(ReadLine line, string last, bool opening = false)
    {
        var first = line.Words[0];
        if (first.Lead.Length > 0)
        {
            if (first.Lead.Length > LongestNumber && first.Lead.All(char.IsAsciiDigit))
            {
                return null;
            }
            return (first.Lead, line with { Words = [first with { Lead = "" }, .. line.Words.Skip(1)] });
        }

        // A figure too small to make out comes back as some odd sign standing alone.
        if (line.Words.Count > 1 && first.Text.Length <= 2 && !first.Text.Any(letter => char.IsLetterOrDigit(letter) || "*†‡§¶—–-.…".Contains(letter)))
        {
            return ($"{LineReader.Unread}", line with { Words = line.Words.Skip(1).ToList() });
        }

        if (line.Words.Count > 1 && Alone().Match(first.Text) is { Success: true } alone && Follows(alone.Groups[1].Value, last, opening))
        {
            return (alone.Groups[1].Value, line with { Words = line.Words.Skip(1).ToList() });
        }

        return Joined().Match(first.Text) is { Success: true } joined && Follows(joined.Groups[1].Value, last, opening)
            ? (joined.Groups[1].Value, line with { Words = [first with { Text = joined.Groups[2].Value }, .. line.Words.Skip(1)] })
            : null;
    }

    /// <summary>Whether a mark can come next after another.</summary>
    public static bool Follows(string mark, string last, bool opening = false)
    {
        if (!int.TryParse(mark, out var number))
        {
            return mark.Length > 0 && !char.IsLetter(mark[0]);
        }
        return number == 1 || (int.TryParse(last, out var before) && number > before && number <= before + (opening ? MissedAtMost : 2)) || last.Length == 0;
    }

    [GeneratedRegex(@"^(\d{1,3}|[*†‡§¶]{1,3})[.,):]?$")]
    private static partial Regex Alone();

    [GeneratedRegex(@"^(\d{1,3}|[*†‡§¶]{1,3})[.)]?([A-Z“‘""'(].*)$")]
    private static partial Regex Joined();
}
