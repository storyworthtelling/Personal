namespace Foreword.Domain.Reading;

/// <summary>A Hebrew or Aramaic word's grammar, said shortly, from the code its text carries: "HR/Ncfsa" is "noun fs".</summary>
public static class HebrewGrammar
{
    // not copy: the names grammars give the verb's stems
    private static readonly IReadOnlyDictionary<char, string> Stems = new Dictionary<char, string>
    {
        ['q'] = "qal", ['N'] = "niphal", ['p'] = "piel", ['P'] = "pual", ['h'] = "hiphil", ['H'] = "hophal", ['t'] = "hithpael", ['u'] = "hothpaal",
        ['v'] = "hishtaphel", ['O'] = "polal", ['D'] = "nithpael", ['c'] = "tiphil", ['Q'] = "qal pass", ['M'] = "hithpaal", ['i'] = "hithpeel", ['a'] = "aphel", ['e'] = "shaphel",
    };

    private static readonly IReadOnlyDictionary<char, string> AramaicStems = new Dictionary<char, string>
    {
        ['q'] = "peal", ['Q'] = "peil", ['p'] = "pael", ['P'] = "hithpeel", ['u'] = "hithpaal", ['h'] = "haphel", ['v'] = "ishtaphel",
    };

    /// <summary>Nothing for a code it doesn't know.</summary>
    public static string Say(string code)
    {
        // The prefixes come first and the endings last; the word itself is what is neither.
        var parts = code.Length > 1 ? code[1..].Split('/') : [];
        var main = parts.LastOrDefault(part => part.Length > 0 && part[0] is not 'S' && part is not ("C" or "c" or "Td" or "R" or "Ti")) ?? parts.LastOrDefault(part => part.Length > 0 && part[0] is not 'S');
        return main is null ? "" : main[0] switch
        {
            'V' => Verb(main, aramaic: code[0] == 'A'),
            'N' when main is ['N', 'c', ..] => Named("noun", main[2..]),
            'N' => "name",
            'A' when main is ['A', 'c' or 'o', ..] => Named("number", main[2..]),
            'A' => Named("adj", main.Length > 2 ? main[2..] : ""),
            'P' when main is ['P', 'i', ..] => "question",
            'P' => main.Length > 2 ? $"pronoun {main[2..]}" : "pronoun",
            'R' => "prep",
            'C' or 'c' => "conj",
            'D' => "adv",
            'T' => Particle(main.Length > 1 ? main[1] : ' '),
            _ => "",
        };
    }

    private static string Verb(string code, bool aramaic)
    {
        if (code.Length < 3)
        {
            return "verb";
        }

        var stem = (aramaic ? AramaicStems.GetValueOrDefault(code[1]) : null) ?? Stems.GetValueOrDefault(code[1], "");
        var (form, rest) = (code[2], code[3..]);
        return (form switch
        {
            'p' or 'q' => $"{stem} perf {rest}",
            'i' or 'w' or 'u' => $"{stem} impf {rest}",
            'j' => $"{stem} jussive {rest}",
            'n' => $"{stem} cohort {rest}",
            'v' => $"{stem} impv {rest}",
            'r' => $"{stem} part {State(rest)}",
            's' => $"{stem} pass part {State(rest)}",
            'c' => $"{stem} inf constr",
            'a' => $"{stem} inf abs",
            _ => stem,
        }).Trim();
    }

    private static string Named(string what, string rest) => $"{what} {State(rest)}".Trim();

    // Gender and number, then how the word stands to the next one.
    private static string State(string rest) => rest.Length < 3 ? rest : rest[2] == 'c' ? $"{rest[..2]} constr" : rest[..2];

    private static string Particle(char kind) => kind switch
    {
        'o' => "object",
        'n' => "negative",
        'r' => "relative",
        'i' => "question",
        'c' => "conj",
        'd' => "article",
        _ => "particle",
    };
}

/// <summary>
/// A Greek word's grammar, said shortly, from either of the codes its texts carry: the New Testament's "V-2AAI-3S" and the
/// Septuagint's "V.AAI3S" are both "aor act 3s".
/// </summary>
public static class GreekGrammar
{
    /// <summary>Nothing for a code it doesn't know.</summary>
    public static string Say(string code)
    {
        var parts = code.Split('+')[0].Split('-', '.');
        var rest = parts.Length > 1 ? parts[1] : "";
        return parts[0] switch
        {
            "V" => Verb(rest, parts.Length > 2 ? parts[2] : ""),
            "N" when rest is "" or "PRI" or "LI" or "OI" => "name",
            "N" => Case("noun", rest),
            "A" when rest is "NUI" => "number",
            "A" => Case("adj", rest.Length > 3 ? rest[..3] : rest),
            "T" or "RA" => Case("art.", rest),
            "P" when rest.Length == 0 => "prep",
            "P" or "D" or "R" or "F" or "S" or "K" or "C" or "Q" or "X" or "I" or "RP" or "RD" or "RR" or "RI" or "RX" when rest.Length > 0 && Cases.Contains(rest.Trim('1', '2', '3').FirstOrDefault()) => Case("pronoun", rest),
            "PREP" => "prep",
            "C" or "CONJ" or "COND" => "conj",
            "D" or "ADV" => "adv",
            "X" or "PRT" => "particle",
            "M" => "number",
            "I" or "INJ" => "interj",
            _ => "",
        };
    }

    private const string Cases = "NGDAV"; // not copy: letters of a code

    private static string Case(string what, string code)
    {
        var person = code.Length > 0 && char.IsDigit(code[0]) ? code[..1] : "";
        var letters = code[person.Length..];
        if (letters.Length == 0 || !Cases.Contains(letters[0]))
        {
            return what;
        }

        // "1SGSN" is my own: whose it is, then the word's case.
        if (letters.Length > 3 && letters[0] is not 'N')
        {
            letters = letters[..3];
        }

        var named = letters[0] switch { 'N' => "nom", 'G' => "gen", 'D' => "dat", 'A' => "acc", _ => "voc" };
        return $"{what} {named} {person}{letters[1..].ToLowerInvariant()}".Trim();
    }

    // Tense, voice and mood, then person and number, or a participle's case.
    private static string Verb(string code, string after)
    {
        var letters = code.TrimStart('1', '2');
        if (letters.Length < 3)
        {
            return "verb";
        }

        var tense = letters[0] switch { 'P' => "pres", 'I' => "impf", 'F' => "fut", 'A' => "aor", 'R' or 'X' => "perf", 'L' or 'Y' => "plup", _ => "" };
        var voice = letters[1] switch { 'A' => "act", 'P' or 'O' => "pass", _ => "mid" };
        var rest = after.Length > 0 ? after : letters[3..];
        return (letters[2] switch
        {
            'N' => $"{tense} {voice} inf",
            'P' => Case($"{tense} {voice} part", rest),
            'M' or 'D' => $"{tense} {voice} impv {rest.ToLowerInvariant()}",
            'S' => $"{tense} {voice} subj {rest.ToLowerInvariant()}",
            'O' => $"{tense} {voice} opt {rest.ToLowerInvariant()}",
            _ => $"{tense} {voice} {rest.ToLowerInvariant()}",
        }).Trim();
    }
}
