namespace Codex.Domain.Books;

/// <summary>
/// The words this book uses, which settle what one line can't: whether a hyphen at a line's end belongs to the word, and
/// whether a word the phone wasn't sure of is a real one.
/// </summary>
public sealed class Vocabulary
{
    private readonly Dictionary<string, int> uses = new(StringComparer.OrdinalIgnoreCase);

    public Vocabulary(IEnumerable<LabelledLine> lines) : this(lines.Select(line => line.Placed.Line))
    {
    }

    public Vocabulary(IEnumerable<ReadLine> lines)
    {
        foreach (var line in lines)
        {
            var words = line.Words;
            for (var i = 0; i < words.Count; i++)
            {
                var word = Bare(words[i].Text);
                // The halves of a word broken over two lines aren't words.
                if (word.Length > 0 && !(i == words.Count - 1 && EndsBroken(words[i].Text)) && i > 0)
                {
                    uses[word] = uses.GetValueOrDefault(word) + 1;
                }
            }
        }
    }

    public int Uses(string word) => uses.GetValueOrDefault(Bare(word));

    public static bool EndsBroken(string text) => text.Length > 1 && text[^1] is '-' or '\u00AD' or '‐' && char.IsLetter(text[^2]);

    /// <summary>The two halves put together, keeping the hyphen only when the book prints the word with one.</summary>
    public string Join(string first, string second)
    {
        var head = first[..^1];
        var whole = Bare(LastPart(head) + second);
        var hyphened = Bare($"{head}-{second}");
        var keeps = first[^1] != '\u00AD'
            && (Uses(hyphened) > Uses(whole) || (Uses(whole) == 0 && second.Length > 0 && char.IsUpper(second[0])));
        return keeps ? $"{head}-{second}" : head + second;
    }

    private static string LastPart(string head) => head[(head.LastIndexOfAny(['—', '–']) + 1)..];

    private static string Bare(string word) => word.Trim('.', ',', ';', ':', '!', '?', '“', '”', '‘', '’', '"', '\'', '(', ')', '[', ']', '—', '–', '…');
}
