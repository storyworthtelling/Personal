using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>Something in the text that may be a verse's number, or a chapter's.</summary>
/// <param name="Line">Its line, and <paramref name="Word"/> its place in it; -1 for a chapter's big number.</param>
/// <param name="Figures">What was read, in figures.</param>
/// <param name="Rest">What is left of its word once the number is gone; empty when the number stood alone.</param>
/// <param name="Skipped">What it costs to say it is no verse's number.</param>
/// <param name="Taken">What it costs to say it is one even when it reads right.</param>
public sealed record VerseMark(int Line, int Word, string Figures, string Rest, double Skipped, double Taken = 0)
{
    public bool IsChapter => Word < 0;
}

/// <summary>Finds what may be a verse's number, however it was read: "22And", "SAnd" for 5, "l0¢As" for 10 and its raised letter.</summary>
public static partial class VerseMarks
{
    public static IEnumerable<VerseMark> Of(ReadLine line, int at)
    {
        for (var i = 0; i < line.Words.Count; i++)
        {
            var word = line.Words[i];
            var next = i + 1 < line.Words.Count ? line.Words[i + 1].Text : "";
            if (Raised().Match(word.Lead) is { Success: true } raised && word.Text.Length > 0)
            {
                yield return new VerseMark(at, i, raised.Groups[1].Value, word.Text, 1.5);
            }
            // "1S" before a word is 15, not a 1 that opens the word S.
            else if (!(next.Length > 0 && word.Text.Length > 1 && Alone().IsMatch(word.Text)) && Joined().Match(word.Text) is { Success: true } joined)
            {
                var figures = string.Concat(joined.Groups[1].Value.Select(BibleHead.Figure));
                yield return new VerseMark(at, i, figures, joined.Groups[2].Value,
                    !joined.Groups[1].Value.Any(char.IsAsciiDigit) ? 0.3 : joined.Groups[1].Value.All(char.IsAsciiDigit) && char.IsUpper(joined.Groups[2].Value[0]) ? 3 : 1.5);
            }
            else if (Alone().Match(word.Text) is { Success: true } alone && next.Length > 0)
            {
                // Out in a poem's margin with white after it, or before a sentence, a number is likely a verse's; before any other word it counts something.
                var margin = i == 0 && line.Words[1].Box.Left - word.Box.Right > line.Size * 0.8;
                var opens = char.IsUpper(next.FirstOrDefault(char.IsLetter));
                // Nothing counts with a figure pushed up against the capital after it.
                var close = alone.Groups[1].Value.All(char.IsAsciiDigit) && White(line, i) < LineReader.Median(Enumerable.Range(0, line.Words.Count - 1).Select(each => White(line, each))) * 0.8;
                yield return new VerseMark(at, i, string.Concat(alone.Groups[1].Value.Select(BibleHead.Figure)), "", margin ? 1 : opens ? (close ? 2.5 : 0.9) : 0.2, margin ? 0 : opens ? 0.3 : 0.9);
            }
        }
    }

    private static double White(ReadLine line, int after) => line.Words[after + 1].Box.Left - line.Words[after].Box.Right;

    [GeneratedRegex(@"^(\d{1,3})\D?$")]
    private static partial Regex Raised();

    // The number, perhaps the raised letter of a reference after it, and the word. A capital taken for a figure is only one
    // when a word that starts again with a capital follows it.
    [GeneratedRegex(@"^((?=[^\d]*\d)(?:[\dlO$|]|[IOSBZ](?!\p{Ll})){1,3}|[lISBZ$](?=\p{Lu}\p{Ll}))(?:[a-z](?=\p{Lu}|[“‘(\[])|[^\p{L}\d\s“‘""'(\[:;.,–—-])?((?:[“‘""'(\[—]*\p{L}|[“‘(\[]).*)$")]
    private static partial Regex Joined();

    [GeneratedRegex(@"^((?=[^\d]*\d)[\dlIOSBZ$]{1,3}|ll)[^\p{L}\d\s;,.–—-]?$")]
    private static partial Regex Alone();
}
