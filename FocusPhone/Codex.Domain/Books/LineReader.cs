namespace Codex.Domain.Books;

/// <summary>
/// Turns the letters of a line into words, telling the raised marks from the words by where they stand: a raised mark is
/// small and its foot hangs clear of the line the other letters stand on.
/// </summary>
public static class LineReader
{
    private const string TallLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZbdfhkl";
    private const string LowLetters = "acemnorsuvwxz";
    private const string RaisedSigns = "*†‡§¶";

    /// <summary>A raised mark the phone saw but couldn't make out. Tiny figures are often read as a quotation mark or a star.</summary>
    public const char Unread = '?';

    // How much of a tall letter's height a low one has, in ordinary book type.
    private const double QuoteHangs = 0.44;
    private const double LowToTall = 0.68;
    private const double RaisedAtMost = 0.82;
    private const double RaisedClear = 0.2;

    // A quotation mark hangs as high as a raised figure and is about a third of a letter tall; a figure is half or more.
    private const double RaisedAtLeast = 0.42;
    private const int Neighbors = 12;
    private const double Beside = 0.7;
    private const int EnoughTall = 3;

    /// <summary>The line these words make, or null when nothing in it can be read.</summary>
    /// <param name="photo">The page itself, which settles what is raised; without it the letters' own boxes do.</param>
    public static ReadLine? From(IEnumerable<IReadOnlyList<ReadSymbol>> words, GreyPhoto? photo = null)
    {
        var held = words.Select(word => word.Where(symbol => symbol.Text.Trim().Length > 0).ToList())
            .Where(word => word.Count > 0).ToList();
        if (held.Count == 0)
        {
            return null;
        }

        var all = held.SelectMany(word => word).ToList();
        var size = SizeOf(all);
        var read = new List<ReadWord>();
        var at = 0;
        foreach (var word in held)
        {
            var raised = word.Select((symbol, i) => IsRaised(symbol, FootAt(all, at + i, size), size)).ToList();
            at += word.Count;
            read.Add(Split(word, raised));
        }
        if (photo is not null)
        {
            read = WithInk(held, read, size, all, photo);
        }

        var capital = read.Count > 1 && IsBigCapital(read[0], size) ? read[0].Box.Bottom : 0;
        var guessed = !all.Any(symbol => TallLetters.Contains(symbol.Text[0]));
        return new ReadLine(Settle(read, size), size, FootAt(all, all.Count / 2, size, all.Count), capital, guessed);
    }

    /// <summary>The height of a line's type: its tall letters', or what its low ones say when it has no tall one.</summary>
    public static double SizeOf(IReadOnlyList<ReadSymbol> symbols)
    {
        var tall = symbols.Where(symbol => TallLetters.Contains(symbol.Text[0])).Select(symbol => symbol.Box.Height).ToList();
        var low = symbols.Where(symbol => LowLetters.Contains(symbol.Text[0])).Select(symbol => symbol.Box.Height / LowToTall).ToList();
        // One tall letter among many low ones may be a speck of the next column, or misread.
        if (tall.Count >= EnoughTall || (tall.Count > 0 && low.Count <= tall.Count * 2))
        {
            return Median(tall);
        }
        return tall.Count + low.Count > 0 ? Median(tall.Concat(low)) : symbols.Max(symbol => symbol.Box.Height);
    }

    public static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[sorted.Count / 2];
    }

    /// <summary>A chapter's big first letter, which hangs down beside the lines after it.</summary>
    internal static bool IsBigCapital(ReadWord word, double size) =>
        word.Text.Length == 1 && char.IsUpper(word.Text[0]) && word.Box.Height > size * 1.6;

    // Where the letters around this one stand. Taken from its neighbors, because a page in an open book curves.
    private static double FootAt(List<ReadSymbol> all, int at, double size, int neighbors = Neighbors)
    {
        // A string of references can go on for a long way with no letter in it.
        for (; ; neighbors *= 2)
        {
            var from = Math.Max(0, at - neighbors);
            var near = all.Skip(from).Take(at + neighbors + 1 - from)
                .Where(symbol => TallLetters.Contains(symbol.Text[0]) || LowLetters.Contains(symbol.Text[0]))
                .Where(symbol => symbol.Box.Height > size * LowToTall * 0.85)
                .Select(symbol => symbol.Box.Bottom).ToList();
            if (near.Count > 0)
            {
                return Median(near);
            }
            if (neighbors >= all.Count)
            {
                return all.Max(symbol => symbol.Box.Bottom);
            }
        }
    }

    private static bool IsRaised(ReadSymbol symbol, double foot, double size) =>
        symbol.Box.Height > size * RaisedAtLeast
        && symbol.Box.Height < size * RaisedAtMost
        && symbol.Box.Bottom < foot - size * RaisedClear;

    private static ReadWord Split(List<ReadSymbol> word, List<bool> raised)
    {
        var lead = raised.TakeWhile(up => up).Count();
        var trail = lead == word.Count ? 0 : raised.AsEnumerable().Reverse().TakeWhile(up => up).Count();
        string Join(IEnumerable<ReadSymbol> symbols) => string.Concat(symbols.Select(symbol => symbol.Text));
        var text = word.Skip(lead).Take(word.Count - lead - trail).ToList();
        return new ReadWord(
            Join(text),
            word.Select(symbol => symbol.Box).Aggregate((all, next) => all.With(next)),
            MarkFrom(word.Take(lead)),
            MarkFrom(word.TakeLast(trail)),
            text.Count == 0 ? 1 : text.Min(symbol => symbol.Sure));
    }

    // Goes over every word's end, and the line's start, with the photo in hand. Where the ink shows a mark, whatever the
    // reader put there is dropped; where it shows none, a sign taken for a mark goes back to being a word's own.
    private static List<ReadWord> WithInk(List<List<ReadSymbol>> held, List<ReadWord> read, double size, List<ReadSymbol> all, GreyPhoto photo)
    {
        var words = read.ToList();
        var before = 0;
        for (var i = 0; i < held.Count; i++)
        {
            var foot = FootAt(all, before + held[i].Count - 1, size);
            var start = FootAt(all, before, size);
            before += held[i].Count;
            bool Stands(ReadSymbol symbol, double at) => char.IsLetterOrDigit(symbol.Text[0]) && !IsRaised(symbol, at, size) && symbol.Box.Bottom > at - size * 0.3;

            var last = held[i].FindLastIndex(symbol => Stands(symbol, foot));
            if (last < 0)
            {
                continue;
            }

            // A line read across a bend can have a word that stands on the line at its end and hangs over it at its start.
            var first = held[i].FindIndex(symbol => Stands(symbol, start));
            if (first >= 0 && held.Take(i).All(word => !word.Any(symbol => Stands(symbol, start))))
            {
                var ahead = RaisedInk.Look(photo, Math.Min(held[0][0].Box.Left, held[i][first].Box.Left - size) - size * 0.6, held[i][first].Box.Left, start, size)
                    .Reading(held[i].Take(first), start - size * QuoteHangs);
                if (ahead.Marks.Count > 0)
                {
                    var mark = Figures(held.Take(i).SelectMany(word => word).Concat(held[i].Take(first)));
                    for (var junk = 0; junk < i; junk++)
                    {
                        words[junk] = words[junk] with { Text = "", Lead = "", Trail = "" };
                    }
                    words[i] = words[i] with { Lead = mark };
                }
            }

            var next = i + 1 < held.Count ? held[i + 1].FindIndex(symbol => Stands(symbol, foot)) : -1;
            var end = held[i][last].Box.Right;
            var right = next >= 0 ? held[i + 1][next].Box.Left : i + 1 < held.Count ? held[i + 1][^1].Box.Right : Math.Max(held[i][^1].Box.Right, end) + size * 0.8;
            var tail = held[i].Skip(last + 1).ToList();
            var ink = RaisedInk.Look(photo, end, right, foot, size).Reading(tail, foot - size * QuoteHangs)
                .Reading(next > 0 ? held[i + 1].Take(next) : [], foot - size * QuoteHangs);
            var opens = words[i].Lead.Length > 0 ? held[i].FindIndex(symbol => Stands(symbol, start)) : 0;
            var stem = string.Concat(held[i].Take(last + 1).Skip(opens).Select(symbol => symbol.Text));
            // The reader can see a figure as a sign and then again as another.
            bool IsTheMark(ReadSymbol symbol) => symbol.Box.Width < size * 0.1 && ink.Marks.Any(mark => symbol.Box.Middle >= mark.Left - 1 && symbol.Box.Middle <= mark.Right + 1);
            var stops = string.Concat(tail.Where(symbol => !IsTheMark(symbol)).Where(symbol => symbol.Text[0] switch
            {
                '.' or ',' or ';' or ':' or ')' or ']' or '-' or '—' or '–' or '…' or '\u00AD' => true,
                '!' or '?' => ink.Stopped,
                '*' or '°' or '®' or '©' or '«' or '»' => ink.Marks.Count == 0 && ink.Quoted,
                _ => ink.Marks.Count == 0 || (ink.Quoted && symbol.Text[0] is '”' or '’' or '"' or '\''),
            }).Select(symbol => symbol.Text));

            // A verse number stands against the word it opens, a note's number against the word it follows.
            // What hangs far out past a line's end belongs to the column beside it.
            double Reaches(Box mark) => tail.Where(symbol => symbol.Box.Middle < mark.Left).Select(symbol => symbol.Box.Right).Append(end).Max();
            var beside = ink.Marks.Where(mark => mark.Left - Reaches(mark) < size * Beside || (next >= 0 && right - mark.Right < size * Beside)).ToList();
            var follows = beside.Where(mark => next < 0 || mark.Left - end < right - mark.Right).ToList();
            words[i] = words[i] with { Text = stem + stops, Trail = follows.Count > 0 ? Figures(tail) : "" };
            if (next >= 0 && beside.Count > follows.Count && words[i + 1].Lead.Length == 0)
            {
                words[i + 1] = words[i + 1] with { Lead = $"{Unread}" };
            }
            else if (next >= 0 && beside.Count == follows.Count)
            {
                words[i + 1] = words[i + 1] with { Lead = "" };
            }
        }
        return words.Where(word => word.Text.Length + word.Lead.Length + word.Trail.Length > 0).ToList();
    }

    private static string Figures(IEnumerable<ReadSymbol> symbols)
    {
        var figures = string.Concat(symbols.Where(symbol => char.IsAsciiDigit(symbol.Text[0]) || symbol.Text[0] is '†' or '‡' or '§').Select(symbol => symbol.Text));
        return figures.Length > 0 ? figures : $"{Unread}";
    }

    private static string MarkFrom(IEnumerable<ReadSymbol> symbols) => string.Concat(symbols.Select(symbol =>
        char.IsLetterOrDigit(symbol.Text[0]) || RaisedSigns.Contains(symbol.Text[0]) ? symbol.Text : $"{Unread}"));

    // A raised mark read as a word of its own belongs to whichever neighbor it stands closer to. A big first letter
    // beside the text belongs to the word it begins.
    private static List<ReadWord> Settle(List<ReadWord> words, double size)
    {
        var settled = new List<ReadWord>();
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var next = i + 1 < words.Count ? words[i + 1] : null;
            if (word.Text.Length > 0)
            {
                if (settled.Count == 0 && next is not null && IsBigCapital(word, size))
                {
                    words[i + 1] = next with { Text = word.Text + next.Text, Box = next.Box with { Left = word.Box.Left } };
                    continue;
                }
                settled.Add(word);
                continue;
            }

            var before = settled.Count > 0 ? word.Box.Left - settled[^1].Box.Right : double.MaxValue;
            var after = next is not null ? next.Box.Left - word.Box.Right : double.MaxValue;
            if (next is not null && after < before)
            {
                words[i + 1] = next with { Lead = word.Lead + next.Lead, Box = next.Box.With(word.Box) };
            }
            else if (settled.Count > 0)
            {
                settled[^1] = settled[^1] with { Trail = settled[^1].Trail + word.Lead, Box = settled[^1].Box.With(word.Box) };
            }
            else
            {
                settled.Add(word with { Text = word.Lead, Lead = "" });
            }
        }
        return settled;
    }
}
