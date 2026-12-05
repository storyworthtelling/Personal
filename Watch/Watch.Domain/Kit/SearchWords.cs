using System.Globalization;
using System.Text;

namespace Watch.Domain.Kit;

/// <summary>
/// The one way the wrist reads a name, or the words typed or said into a search, as words to match (P14 B6, C4): lower case,
/// accents taken off, an apostrophe joining its word ("Juniper’s" is "junipers"), split at anything that is not a letter or
/// a digit, so a dictation's punctuation never matters. Dash's Rolodex and Wave's search match alike.
/// </summary>
public static class SearchWords
{
    public static IReadOnlyList<string> Of(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return [];
        }
        var plain = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark || character is '\'' or '’' or 'ʼ')
            {
                continue;
            }
            plain.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
        }
        return plain.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Whether every word asked begins a word of the name; nothing asked matches nothing.</summary>
    public static bool Match(IReadOnlyList<string> asked, IReadOnlyList<string> name) =>
        asked.Count > 0 && asked.All(word => name.Any(said => said.StartsWith(word, StringComparison.Ordinal)));
}
