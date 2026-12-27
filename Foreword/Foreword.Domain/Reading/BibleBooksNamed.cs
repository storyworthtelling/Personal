using System.Text.RegularExpressions;
using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>The books of the Bible a title names: "1 &amp; 2 Thessalonians", "Paul for Everyone: The Prison Letters".</summary>
public static partial class BibleBooksNamed
{
    // not copy: the names a volume of several goes by
    private static readonly IReadOnlyList<(string Name, string[] Books)> Groups =
    [
        ("prison letters", ["Ephesians", "Philippians", "Colossians", "Philemon"]),
        ("prison epistles", ["Ephesians", "Philippians", "Colossians", "Philemon"]),
        ("pastoral letters", ["1 Timothy", "2 Timothy", "Titus"]),
        ("pastoral epistles", ["1 Timothy", "2 Timothy", "Titus"]),
        ("letters of john", ["1 John", "2 John", "3 John"]),
        ("epistles of john", ["1 John", "2 John", "3 John"]),
        ("early christian letters", ["James", "1 Peter", "2 Peter", "1 John", "2 John", "3 John", "Jude"]),
        ("song of songs", ["Song of Solomon"]),
        ("psalm", ["Psalms"]),
    ];

    public static IReadOnlyList<int> In(string title)
    {
        var said = Spaces().Replace(title.ToLowerInvariant().Replace("&", " and "), " ");
        var found = new SortedSet<int>();
        foreach (var (name, books) in Groups.Where(group => Whole(said, group.Name) >= 0))
        {
            found.UnionWith(books.Select(At));
            said = said.Remove(Whole(said, name), name.Length);
        }
        // "1 and 2 Timothy", "First and Second Peter", "1, 2 and 3 John".
        said = Counted().Replace(said, match =>
        {
            foreach (Match number in Numbered().Matches(match.Groups["numbers"].Value))
            {
                var digit = number.Value switch { "1" or "i" or "first" => 1, "2" or "ii" or "second" => 2, _ => 3 };
                if (At($"{digit} {match.Groups["name"].Value}") is >= 0 and var book)
                {
                    found.Add(book);
                }
            }
            return " ";
        });
        for (var i = 0; i < BibleCanon.Books.Count; i++)
        {
            if (!char.IsDigit(BibleCanon.Books[i].Name[0]) && Whole(said, BibleCanon.Books[i].Name.ToLowerInvariant()) >= 0)
            {
                found.Add(i);
            }
        }
        return [.. found];
    }

    private static int At(string name) => BibleCanon.Books.ToList().FindIndex(book => string.Equals(book.Name, name, StringComparison.OrdinalIgnoreCase));

    private static int Whole(string said, string name) => Regex.Match(said, $@"(?<!\p{{L}}){Regex.Escape(name)}(?!\p{{L}})") is { Success: true } match ? match.Index : -1;

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\b(?<numbers>(?:[1-3]|i{1,3}|first|second|third)(?:(?:\s*,\s*|\s+and\s+|\s*[-–]\s*)+(?:[1-3]|i{1,3}|second|third))*)\s+(?<name>samuel|kings|chronicles|corinthians|thessalonians|timothy|peter|john)\b")]
    private static partial Regex Counted();

    [GeneratedRegex(@"[1-3]|\bi{1,3}\b|first|second|third")]
    private static partial Regex Numbered();
}
