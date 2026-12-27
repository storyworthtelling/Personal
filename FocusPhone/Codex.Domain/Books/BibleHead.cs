namespace Codex.Domain.Books;

/// <summary>What the line at the head of a Bible's page says is on it.</summary>
/// <param name="Book">The book, by its place in <see cref="BibleCanon.Books"/>.</param>
/// <param name="Chapter">The chapter, or null when only the book is named.</param>
/// <param name="Verse">The verse, or null when it names none, as over a map.</param>
public readonly record struct BibleHead(int Book, int? Chapter, int? Verse)
{
    private const int MostWords = 10;
    private const int LongEnoughToMisread = 5;

    /// <summary>Reads "1 KINGS 17:22", "518 1 Kings 17:22–18:5", "INTRODUCTION: AMOS". Null for anything else.</summary>
    public static BibleHead? Read(string text)
    {
        var words = text.Split([' ', '|', '\t'], StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count is 0 or > MostWords)
        {
            return null;
        }
        for (var at = 0; at < words.Count; at++)
        {
            for (var book = 0; book < BibleCanon.Books.Count; book++)
            {
                if (NameLength(words, at, book) is not { } length)
                {
                    continue;
                }
                // Only a page number, or a word saying what it introduces, stands before a book's name.
                var before = words.Take(at).ToList();
                if (before.Any(word => Number(word) is null && !IsLeading(word)))
                {
                    return null;
                }
                return Placed(book, words.Skip(at + length).ToList(), before.Exists(word => Number(word) is null));
            }
        }
        return null;
    }

    private static bool IsLeading(string word) =>
        Phrase.Folded(word) is "introduction" or "intro" or "to" or "the" or "book" or "of" or "" or "gospel" or "according" or "letter" or "epistle"; // not copy: words read off a page

    private static BibleHead? Placed(int book, List<string> after, bool introduces)
    {
        if (introduces)
        {
            return after.All(word => Number(word) is not null) ? new BibleHead(book, null, null) : null;
        }
        // The place may be read in pieces, "17 :22", and may run on, "17:22–18:5".
        var numbers = string.Concat(after.Select((word, i) => i > 0 && !":.;–—-".Contains(word[0]) && !":.;–—-".Contains(after[i - 1][^1]) ? " " + word : word))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (numbers.Length == 0)
        {
            return new BibleHead(book, null, null);
        }
        var place = numbers[0].Split(['–', '—', '-'])[0].Split(':', '.', ';');
        if (place.Length > 2 || place.Any(part => Number(part) is null) || numbers.Skip(1).Any(word => word.Any(char.IsLetter) && Number(word) is null))
        {
            return null;
        }
        var (first, second) = (Number(place[0])!.Value, place.Length == 2 ? Number(place[1]) : null);
        if (BibleCanon.Books[book].Verses.Count == 1 && second is null)
        {
            return BibleCanon.Has(book, 1, first) ? new BibleHead(book, 1, first) : null;
        }
        return BibleCanon.Has(book, first, second ?? 1) ? new BibleHead(book, first, second) : null;
    }

    // How many words the book's name takes up here, or null when it isn't here.
    private static int? NameLength(List<string> words, int at, int book)
    {
        foreach (var name in Names(BibleCanon.Books[book].Name))
        {
            var parts = name.Split(' ');
            if (at + parts.Length > words.Count)
            {
                continue;
            }
            var same = true;
            for (var i = 0; same && i < parts.Length; i++)
            {
                same = char.IsDigit(parts[i][0]) ? Number(words[at + i]) == parts[i][0] - '0' || words[at + i] == new string('I', parts[i][0] - '0') : Alike(words[at + i], parts[i]);
            }
            if (same)
            {
                return parts.Length;
            }
        }
        return null;
    }

    private static IEnumerable<string> Names(string name) => name switch
    {
        "Psalms" => ["Psalms", "Psalm"], // not copy: names read off a page
        "Song of Solomon" => ["Song of Solomon", "Song of Songs"], // not copy: names read off a page
        _ => [name],
    };

    // A long name can lose a letter in the reading; a short one is too easily another.
    private static bool Alike(string word, string name)
    {
        var (read, wanted) = (Phrase.Folded(word), Phrase.Folded(name));
        if (read == wanted)
        {
            return true;
        }
        return wanted.Length >= LongEnoughToMisread && Math.Abs(read.Length - wanted.Length) <= 1 && BookAsks.Apart(read, wanted) <= 1;
    }

    /// <summary>A number as the reader may give it, with an l or an I for a 1 and an O for a 0.</summary>
    internal static int? Number(string text)
    {
        var bare = text.Trim(',', '.', '(', ')', '[', ']', '|');
        if (bare.Length is 0 or > 4 || !bare.Any(letter => char.IsAsciiDigit(letter) || letter is 'l' or 'I' or 'L'))
        {
            return null;
        }
        var figures = string.Concat(bare.Select(Figure));
        return int.TryParse(figures, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;
    }

    /// <summary>The figure a letter is likely to have been, or the letter.</summary>
    internal static char Figure(char letter) => letter switch
    {
        'l' or 'I' or 'L' or '|' or '!' => '1',
        'O' or 'o' => '0',
        'S' or '$' => '5',
        'B' => '8',
        'Z' => '2',
        _ => letter,
    };
}
