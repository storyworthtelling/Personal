using System.Globalization;
using System.Text;

namespace Folio.Domain.Jackets;

/// <summary>
/// Whether a jacket's lettering spells its book's title (owner's ruling, Phase 2, release 1: the jacket
/// letters its own title, as a real jacket does). The words read off the jacket must be the title's words,
/// in order and nothing else: case, line breaks, apostrophe style and punctuation are not the title's
/// spelling, so they are set aside; a wrong letter, a missing word or an added "A novel" is a miss.
/// </summary>
public static class JacketLettering
{
    /// <summary>How many lettered jackets are painted before one comes back wordless.</summary>
    public const int Tries = 2;

    public static bool Reads(string title, string? lettered) =>
        !string.IsNullOrWhiteSpace(lettered) && Words(title).SequenceEqual(Words(lettered));

    private static IReadOnlyList<string> Words(string text)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        foreach (var character in text.Normalize(NormalizationForm.FormC))
        {
            if (char.IsLetterOrDigit(character))
                word.Append(char.ToLower(character, CultureInfo.InvariantCulture));
            else if (character is '\'' or '’' or '‘')
                continue; // an apostrophe joins its word whichever way it curls
            else if (word.Length > 0)
            {
                words.Add(word.ToString());
                word.Clear();
            }
        }
        if (word.Length > 0)
            words.Add(word.ToString());
        return words;
    }
}

/// <summary>
/// What a jacket is painted from when Claude wrote no brief: the genre's own jackets and the book's
/// logline, so a jacket is never painted from nothing.
/// </summary>
public static class JacketBrief
{
    public static string OrPlain(string? brief, string genre, string logline)
    {
        if (!string.IsNullOrWhiteSpace(brief))
            return brief.Trim();
        var kind = string.IsNullOrWhiteSpace(genre) ? "literary novel" : genre;
        var about = string.IsNullOrWhiteSpace(logline) ? string.Empty : $" The book is about: {logline}";
        return $"A jacket for a {kind}, in the manner of that genre’s best-selling jackets: one strong image " +
               $"that reads at a glance and at thumbnail size.{about}";
    }
}
