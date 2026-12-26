namespace Codex.Domain.Charts;

/// <summary>
/// Cuts a word where it is sung, into as many pieces as <see cref="SungLines.Syllables"/> counts: before an ending of its
/// own (keep-er, turn-ing), between two consonants (har-bour), else before the one (mu-sic).
/// </summary>
public static class Syllable
{
    private static readonly string[] Endings = ["er", "ers", "ing", "ings", "ed", "est", "en", "y"];
    private static readonly string[] Together =
        ["th", "sh", "ch", "ph", "wh", "ck", "gh", "bl", "br", "cl", "cr", "dr", "fl", "fr", "gl", "gr", "pl", "pr", "sl", "sp", "st", "tr", "tw", "qu"];

    public static IReadOnlyList<string> Cut(string word)
    {
        // Where each letter is in the word as written, with its commas and apostrophes.
        var where = Enumerable.Range(0, word.Length).Where(at => char.IsLetter(word[at])).ToArray();
        var letters = where.Select(at => char.ToLowerInvariant(word[at])).ToArray();
        var starts = SungLines.Sounded(letters);
        var pieces = new List<string>();
        var from = 0;
        for (var i = 1; i < starts.Count; i++)
        {
            var cut = where[CutBefore(letters, starts[i], i == starts.Count - 1)];
            pieces.Add(word[from..cut]);
            from = cut;
        }
        pieces.Add(word[from..]);
        return pieces;
    }

    private static int CutBefore(char[] letters, int vowel, bool last)
    {
        var consonants = 0;
        while (vowel - consonants > 0 && !SungLines.IsVowel(letters[vowel - consonants - 1]))
        {
            consonants++;
        }

        var doubled = consonants >= 2 && letters[vowel - 1] == letters[vowel - 2];
        if (doubled)
        {
            return vowel - 1;
        }
        if (last && Endings.Contains(new string(letters[vowel..])))
        {
            return vowel;
        }
        if (consonants >= 2 && Together.Contains(new string(letters[(vowel - 2)..vowel])))
        {
            return vowel - 2;
        }
        return vowel - Math.Min(1, consonants);
    }
}
