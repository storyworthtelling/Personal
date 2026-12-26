using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>A word with the chord over it, if one lands there. No text is a chord played where nobody sings.</summary>
/// <param name="Chord">Which of the chart's chords.</param>
public readonly record struct SungWord(string Text, int? Chord);

/// <param name="From">When it starts being sung, in seconds.</param>
public sealed record SungLine(IReadOnlyList<SungWord> Words, double From = 0)
{
    /// <summary>The line cut at its chords, each with the words sung until the next: what the page lays out.</summary>
    public IReadOnlyList<SungWord> Pieces
    {
        get
        {
            var pieces = new List<SungWord>();
            foreach (var word in Words)
            {
                if (pieces.Count == 0 || word.Chord is not null)
                {
                    pieces.Add(word);
                }
                else
                {
                    pieces[^1] = pieces[^1] with { Text = $"{pieces[^1].Text} {word.Text}".Trim() };
                }
            }
            return pieces;
        }
    }

    // By its words alone, each compared by value.
    public bool Equals(SungLine? other) => other is not null && Words.SequenceEqual(other.Words);

    public override int GetHashCode() => Words.Count;
}

/// <summary>A section and what is sung in it; none is a stretch to show as bars.</summary>
public sealed record SungSection(int Section, IReadOnlyList<SungLine> Lines);

/// <summary>
/// Sets each chord over the word being sung when it is played. The words are timed a line at a time, so where a word falls
/// inside its line is worked out from its syllables; the owner can move a chord a word along where that came out wrong.
/// </summary>
public static class SungLines
{
    // The share of the time to the next line that is spent singing this one.
    private const double SungShare = 0.9;
    private const double SlowerThanUsual = 1.3;

    public static IReadOnlyList<SungSection> Find(SongChart chart, Lyrics words)
    {
        var lines = Lines(chart, words);
        var beat = 60 / chart.Grid.BeatsPerMinute;
        return
        [
            .. chart.Sections.Select((section, at) =>
            {
                var sung = lines.Where(line => line.Section == at).ToList();
                return new SungSection(at, sung.Count == 0 ? [] : Placed(chart, section, sung, beat / 2));
            }),
        ];
    }

    /// <summary>Whether moving a chord that many words changes anything, so a move that can't isn't offered.</summary>
    public static bool CanMove(SongChart chart, Lyrics words, int chord, int by) =>
        !Find(ChartEdits.MoveWords(chart, chord, by), words).SelectMany(section => section.Lines)
            .SequenceEqual(Find(chart, words).SelectMany(section => section.Lines));

    private sealed record Line(int Section, double From, double Until, string[] Words, double[] Starts);

    private static List<Line> Lines(SongChart chart, Lyrics words)
    {
        if (!words.Timed)
        {
            return [];
        }

        var end = chart.Grid.Beats[^1];
        var timed = words.Lines.Select((line, at) => (
            Words: line.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries),
            From: line.At.TotalSeconds,
            Until: at + 1 < words.Lines.Count ? words.Lines[at + 1].At.TotalSeconds : Math.Max(end, line.At.TotalSeconds)))
            .Where(line => line.Words.Length > 0 && line.From < end)
            .ToList();
        if (timed.Count == 0)
        {
            return [];
        }

        var pace = timed.Select(line => (line.Until - line.From) / line.Words.Sum(Syllables)).Order().ElementAt((timed.Count - 1) / 2);
        return
        [
            .. timed.Select(line =>
            {
                var syllables = line.Words.Select(Syllables).ToList();
                var all = syllables.Sum();
                var lasts = Math.Min(SungShare * (line.Until - line.From), SlowerThanUsual * pace * all);
                var starts = syllables.Select((_, word) => line.From + (lasts * syllables.Take(word).Sum() / all)).ToArray();
                return new Line(SectionAt(chart, line.From), line.From, line.From + lasts, line.Words, starts);
            }),
        ];
    }

    /// <summary>Every syllable of the song with the moment it is sung, a line at a time.</summary>
    internal static IReadOnlyList<IReadOnlyList<(string Text, bool GoesOn, double At)>> Sung(SongChart chart, Lyrics words) =>
    [
        .. Lines(chart, words).Select(line => (IReadOnlyList<(string, bool, double)>)
        [
            .. line.Words.SelectMany((word, at) =>
            {
                var parts = Syllable.Cut(word);
                var until = at + 1 < line.Words.Length ? line.Starts[at + 1] : line.Until;
                return parts.Select((part, which) => (part, which + 1 < parts.Count, line.Starts[at] + ((until - line.Starts[at]) * which / parts.Count)));
            }),
        ]),
    ];

    // The same allowance the sections are found with: first words often come just before their bar.
    private static int SectionAt(SongChart chart, double time)
    {
        var bar = (int)Math.Floor((chart.Grid.PlaceOf(time) / chart.Grid.BeatsInBar) + SectionFinder.EarlyBy);
        var at = chart.Sections.Count - 1;
        while (at > 0 && chart.Sections[at].Bar > bar)
        {
            at--;
        }
        return at;
    }

    private static List<SungLine> Placed(SongChart chart, ChartSection section, List<Line> lines, double early)
    {
        var from = section.Bar * chart.Grid.BeatsInBar;
        var until = from + (section.Bars * chart.Grid.BeatsInBar);
        var onLine = lines.Select(_ => new List<(int Chord, double At)>()).ToList();
        for (var chord = 0; chord < chart.Chords.Count; chord++)
        {
            var placed = chart.Chords[chord];
            if (placed.End > from && placed.Beat < until)
            {
                // One held over from the section before is written again at the head of this one.
                var at = chart.Grid.TimeAt(Math.Max(placed.Beat, from));
                onLine[Math.Max(0, lines.FindLastIndex(line => line.From - early <= at))].Add((chord, at));
            }
        }

        return [.. lines.Select((line, at) => new SungLine(Over(chart, line, onLine[at], early), line.From))];
    }

    private static List<SungWord> Over(SongChart chart, Line line, List<(int Chord, double At)> chords, double early)
    {
        var before = new List<SungWord>();
        var over = new int?[line.Words.Length];
        var after = new List<SungWord>();
        var last = -1;
        foreach (var (chord, at) in chords)
        {
            // One before the first word or after the last stands on its own.
            var word = at < line.From - early ? -1
                : at > line.Until + early ? line.Words.Length
                : Enumerable.Range(0, line.Words.Length).MinBy(which => Math.Abs(line.Starts[which] - at));
            word = Math.Clamp(word + chart.Chords[chord].WordsLater, -1, line.Words.Length);
            if (word < 0 && last < 0)
            {
                before.Add(new SungWord(string.Empty, chord));
                continue;
            }

            word = Math.Max(last + 1, word);
            if (word >= line.Words.Length)
            {
                after.Add(new SungWord(string.Empty, chord));
            }
            else
            {
                over[word] = chord;
            }
            last = Math.Min(word, line.Words.Length);
        }
        return [.. before, .. line.Words.Select((text, word) => new SungWord(text, over[word])), .. after];
    }

    /// <summary>How many syllables a word is sung on: its runs of vowels, a silent last e left out.</summary>
    public static int Syllables(string word) => Math.Max(1, Sounded([.. word.ToLowerInvariant().Where(char.IsLetter)]).Count);

    /// <summary>Where each sounded run of vowels starts in a word of lower-case letters.</summary>
    internal static IReadOnlyList<int> Sounded(char[] letters)
    {
        var starts = new List<int>();
        for (var i = 0; i < letters.Length; i++)
        {
            var begins = IsVowel(letters[i]) && (i == 0 || !IsVowel(letters[i - 1]));
            var silent = i == letters.Length - 1 && letters[i] == 'e' && starts.Count > 0 && !(i > 1 && letters[i - 1] == 'l' && !IsVowel(letters[i - 2]));
            if (begins && !silent)
            {
                starts.Add(i);
            }
        }
        return starts;
    }

    internal static bool IsVowel(char letter) => letter is 'a' or 'e' or 'i' or 'o' or 'u' or 'y' or 'à' or 'á' or 'è' or 'é' or 'ì' or 'í' or 'ò' or 'ó' or 'ù' or 'ú';
}
