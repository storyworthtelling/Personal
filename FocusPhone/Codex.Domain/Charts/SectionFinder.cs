using System.Globalization;
using Codex.Domain.Music;

namespace Codex.Domain.Charts;

public enum SectionKind
{
    Intro,
    Verse,
    Chorus,
    Bridge,
    Instrumental,
    Ending,

    /// <summary>A part of a piece nobody sings: A, B, C.</summary>
    Part,
}

/// <summary>A stretch of whole bars with a name.</summary>
public sealed record ChartSection(int Bar, int Bars, SectionKind Kind, string Name);

/// <summary>
/// Divides a song into its sections. With timed words, the lines that come back together are the chorus, what is sung
/// between is a verse, and where nobody sings is an intro, an instrumental or an ending. With none, stretches of eight bars
/// with the same chords share a letter.
/// </summary>
public static class SectionFinder
{
    /// <summary>How far before its bar, in bars, a line may start and still belong to it.</summary>
    internal const double EarlyBy = 0.3;

    private const int PartBars = 8;
    private const int MostParts = 8;
    private const double SamePart = 0.7;

    public static IReadOnlyList<ChartSection> Find(BeatGrid grid, IReadOnlyList<PlacedChord> chords, Lyrics? words)
    {
        var bars = ByBar(grid, chords);
        var lines = words is { Timed: true } ? Lines(grid, words) : [];
        return lines.Count == 0 ? Parts(bars) : Sung(bars, lines);
    }

    /// <summary>
    /// The chart with its sections named from words that couldn't be fetched when it was made, or null when there is nothing
    /// to change: no timed words, or sections already named by them or by the owner.
    /// </summary>
    public static SongChart? Named(SongChart chart, Lyrics words) =>
        words.Timed && chart.Sections.All(section => section.Kind == SectionKind.Part && section.Name.Length == 1)
        && Find(chart.Grid, chart.Chords, words) is var sections && sections.Any(section => section.Kind != SectionKind.Part)
            ? chart with { Sections = sections }
            : null;

    private sealed record Line(int Bar, string Words, bool AfterARest);

    private static List<Line> Lines(BeatGrid grid, Lyrics words)
    {
        var lines = new List<Line>();
        var rested = false;
        foreach (var line in words.Lines)
        {
            var folded = Folded(line.Text);
            if (folded.Length == 0)
            {
                rested = lines.Count > 0;
                continue;
            }

            // The first words often come just before the bar they belong to.
            var bar = (int)Math.Floor((grid.PlaceOf(line.At.TotalSeconds) / grid.BeatsInBar) + EarlyBy);
            if (bar < grid.Bars)
            {
                lines.Add(new Line(Math.Max(0, bar), folded, rested));
                rested = false;
            }
        }
        return lines;
    }

    internal static string Folded(string text) =>
        string.Join(' ', new string([.. text.Normalize(System.Text.NormalizationForm.FormD)
                .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark && letter is not ('’' or '\''))
                .Select(letter => char.IsLetterOrDigit(letter) ? char.ToLowerInvariant(letter) : ' ')])
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static List<ChartSection> Sung(string[] bars, List<Line> lines)
    {
        // How long a line usually lasts: past that, nobody is singing.
        var usual = lines.Count < 2 ? 2 : Math.Max(1, lines.Zip(lines.Skip(1), (a, b) => b.Bar - a.Bar).Order().ElementAt((lines.Count - 1) / 2));
        int Quiet(int line) => Math.Min(bars.Length, lines[line].Bar + usual);
        bool Breaks(int line) => lines[line].AfterARest || lines[line].Bar - lines[line - 1].Bar > Math.Max(2 * usual, usual + 2);

        var chorus = Chorus(lines);
        var stanzas = new List<(int First, int Last, bool Chorus)>();
        for (var line = 0; line < lines.Count;)
        {
            var sung = chorus is { } found && Returns(lines, line, found.First, found.Count);
            var next = sung ? line + chorus!.Value.Count : line + 1;
            while (!sung && next < lines.Count && !Breaks(next) && !(chorus is { } start && Returns(lines, next, start.First, start.Count)))
            {
                next++;
            }
            stanzas.Add((line, next - 1, sung));
            line = next;
        }

        var sections = new List<ChartSection>();
        var at = 0;
        var (verses, choruses) = (0, 0);
        string[]? verse = null;
        foreach (var (first, last, sung) in stanzas)
        {
            var from = Math.Max(at, lines[first].Bar);
            var to = last + 1 < lines.Count ? Math.Max(from, lines[last + 1].Bar) : bars.Length;
            if (to - Quiet(last) >= (last + 1 < lines.Count ? 2 : 1))
            {
                to = Math.Max(from, Quiet(last));
            }
            if (to == from)
            {
                continue; // two short stanzas in one bar: the first has it
            }

            Rest(from);
            var pattern = bars[from..to];
            if (sung)
            {
                choruses++;
                sections.Add(new ChartSection(from, to - from, SectionKind.Chorus, "Chorus"));
            }
            else if (choruses >= 2 && verse is not null && Alike(pattern, verse) < SamePart)
            {
                sections.Add(new ChartSection(from, to - from, SectionKind.Bridge, "Bridge"));
            }
            else
            {
                verse ??= pattern;
                sections.Add(new ChartSection(from, to - from, SectionKind.Verse, $"Verse {++verses}"));
            }
            at = to;
        }

        Rest(bars.Length);
        return sections;

        void Rest(int until)
        {
            if (until > at)
            {
                var kind = sections.Count == 0 ? SectionKind.Intro : until == bars.Length ? SectionKind.Ending : SectionKind.Instrumental;
                sections.Add(new ChartSection(at, until - at, kind, kind.ToString()));
                at = until;
            }
        }
    }

    // The run of two lines or more that comes back most, weighing how long it is by how often it returns.
    private static (int First, int Count)? Chorus(List<Line> lines)
    {
        (int First, int Count)? best = null;
        var most = 0;
        for (var first = 0; first < lines.Count; first++)
        {
            for (var count = 2; first + count <= lines.Count && !lines[first + count - 1].AfterARest; count++)
            {
                var times = 0;
                for (var line = first + count; line + count <= lines.Count; line++)
                {
                    if (Returns(lines, line, first, count))
                    {
                        times++;
                        line += count - 1;
                    }
                }
                if (times == 0)
                {
                    break;
                }
                if (count * times > most)
                {
                    (best, most) = ((first, count), count * times);
                }
            }
        }
        return best;
    }

    private static bool Returns(List<Line> lines, int at, int first, int count) =>
        at + count <= lines.Count && Enumerable.Range(0, count).All(line => lines[at + line].Words == lines[first + line].Words);

    private static List<ChartSection> Parts(string[] bars)
    {
        for (var length = PartBars; ; length *= 2)
        {
            var letters = new List<string[]>();
            var sections = new List<ChartSection>();
            for (var bar = 0; bar < bars.Length; bar += length)
            {
                var stretch = bars[bar..Math.Min(bars.Length, bar + length)];
                var letter = letters.FindIndex(known => Alike(stretch, known) >= SamePart);
                if (letter < 0)
                {
                    letter = letters.Count;
                    letters.Add(stretch);
                }

                var name = ((char)('A' + (letter % 26))).ToString();
                if (sections.Count > 0 && (sections[^1].Name == name || stretch.Length <= length / 4))
                {
                    sections[^1] = sections[^1] with { Bars = sections[^1].Bars + stretch.Length };
                }
                else
                {
                    sections.Add(new ChartSection(bar, stretch.Length, SectionKind.Part, name));
                }
            }
            if (letters.Count <= MostParts)
            {
                return sections;
            }
        }
    }

    private static double Alike(string[] a, string[] b)
    {
        var shorter = Math.Min(a.Length, b.Length);
        return shorter == 0 ? 0 : (double)Enumerable.Range(0, shorter).Count(bar => a[bar] == b[bar]) / shorter;
    }

    // What each bar's chords are, leaving out sevenths and basses, which a second time through often changes.
    private static string[] ByBar(BeatGrid grid, IReadOnlyList<PlacedChord> chords) =>
    [
        .. Enumerable.Range(0, grid.Bars).Select(bar => string.Join(' ', chords
            .Where(chord => chord.Beat < (bar + 1) * grid.BeatsInBar && chord.Beat + chord.Beats > bar * grid.BeatsInBar)
            .Select(chord => $"{chord.Chord.Triad.Root}{chord.Chord.Triad.Kind}"))),
    ];
}
