using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Foreword.Domain.Reading;

/// <summary>A word of a source text and the verse it stands in.</summary>
/// <param name="Book">Counted from 0.</param>
public sealed record SourceWord(int Book, int Chapter, int Verse, InterlinearWord Word);

/// <summary>
/// Reads the lines of STEPBible's Hebrew Old Testament and Greek New Testament (STEPBible.org, CC BY 4.0), which carry a word
/// each. Their chapters and verses are numbered as an English Bible's are.
/// </summary>
public static partial class StepBible
{
    // not copy: how the files name the books, in order
    private static readonly string[] Codes =
    [
        "Gen", "Exo", "Lev", "Num", "Deu", "Jos", "Jdg", "Rut", "1Sa", "2Sa", "1Ki", "2Ki", "1Ch", "2Ch", "Ezr", "Neh", "Est", "Job", "Psa", "Pro", "Ecc", "Sng",
        "Isa", "Jer", "Lam", "Ezk", "Dan", "Hos", "Jol", "Amo", "Oba", "Jon", "Mic", "Nam", "Hab", "Zep", "Hag", "Zec", "Mal",
        "Mat", "Mrk", "Luk", "Jhn", "Act", "Rom", "1Co", "2Co", "Gal", "Eph", "Php", "Col", "1Th", "2Th", "1Ti", "2Ti", "Tit", "Phm", "Heb", "Jas", "1Pe", "2Pe", "1Jn", "2Jn", "3Jn", "Jud", "Rev",
    ];

    private const string StandardEdition = "NA28"; // not copy: the edition's short name
    private const string SeptuagintsAlone = "X"; // not copy: the file's mark
    private const int HebrewColumns = 12;
    private const int GreekColumns = 6;

    /// <summary>The word a line carries and where it stands, or null for a line that isn't a word of the text.</summary>
    public static SourceWord? Read(string line)
    {
        if (Reference().Match(line) is not { Success: true } at || Array.IndexOf(Codes, at.Groups["book"].Value) is not (>= 0 and var book))
        {
            return null;
        }

        var parts = line.Split('\t');
        if ((book < InterlinearChapter.FirstOfTheNew ? Hebrew(parts, at.Groups["kind"].Value) : Greek(parts)) is not { } word)
        {
            return null;
        }

        // A psalm's title is numbered 0, and is read with its first verse.
        return new SourceWord(book, Number(at.Groups["chapter"]), Math.Max(1, Number(at.Groups["verse"])), word);
    }

    private static InterlinearWord? Hebrew(string[] parts, string kind)
    {
        if (parts.Length < HebrewColumns || kind == SeptuagintsAlone || Pointed(parts[1]) is not { Length: > 0 } word)
        {
            return null;
        }

        var lemma = MainWord().Match(parts[11]) is { Success: true } main ? Pointed(main.Groups["word"].Value) : "";
        return new InterlinearWord(word, Sound(parts[2]), English(parts[3]), lemma, HebrewGrammar.Say(parts[5]));
    }

    private static InterlinearWord? Greek(string[] parts)
    {
        if (parts.Length < GreekColumns || !parts[5].Contains(StandardEdition, StringComparison.Ordinal) || WordAndSound().Match(parts[1]) is not { Success: true } said)
        {
            return null;
        }

        var lemma = parts[4].Split('=')[0].Split(',')[0].Trim();
        var code = parts[3].Split('=') is [_, var first, ..] ? first.Split(' ', '+', '|')[0] : "";
        return new InterlinearWord(said.Groups["word"].Value.Normalize(NormalizationForm.FormC), said.Groups["sound"].Value, English(parts[2]), lemma.Normalize(NormalizationForm.FormC), GreekGrammar.Say(code));
    }

    // The points are kept; the chanting marks, the joints between a word's parts and the marks for the reader's eye go.
    private static string Pointed(string word) => string.Concat(word.Where(letter => letter is >= '\u05B0' and <= '\u05BC' or '\u05BE' or '\u05C1' or '\u05C2' or '\u05C7' or >= '\u05D0' and <= '\u05EA' or ' ')).Trim();

    private static string Sound(string said) => string.Concat(said.Where(letter => letter is not ('.' or '/'))).Trim('-', '\'', ' ').Replace('\'', '’').ToLowerInvariant();

    private static string English(string said) => Spaces().Replace(
        said.Replace("<obj.>", "(obj.)", StringComparison.Ordinal).Replace('<', '(').Replace('>', ')').Replace('/', ' ').Replace('\'', '’'), " ").Trim();

    private static int Number(Group group) => int.Parse(group.Value, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<book>\w{3})\.(?<chapter>\d+)\.(?<verse>\d+)[^\t#]*#\d+=(?<kind>[^\t]+)\t", RegexOptions.ExplicitCapture)]
    private static partial Regex Reference();

    [GeneratedRegex(@"\{H\w+=(?<word>[^=}]+)=")]
    private static partial Regex MainWord();

    [GeneratedRegex(@"^(?<word>\S.*?) ?\((?<sound>[^)]*)\)")]
    private static partial Regex WordAndSound();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
