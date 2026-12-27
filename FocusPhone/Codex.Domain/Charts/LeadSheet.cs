using Codex.Domain.Music;
using Storyworthtelling.Time;

namespace Codex.Domain.Charts;

/// <summary>A chord and the words sung until the next. Either may be empty.</summary>
public readonly record struct LeadPiece(string Chord, string Text);

public sealed record LeadLine(IReadOnlyList<LeadPiece> Pieces);

/// <summary>A section of the printed chart: words with their chords, else bars; neither is one that only says it comes again.</summary>
/// <param name="Inset">A chorus, which is set in from the verses.</param>
/// <param name="Bars">What each bar holds, four to a line.</param>
public sealed record LeadSection(string Name, bool Inset, IReadOnlyList<LeadLine> Lines, IReadOnlyList<IReadOnlyList<string>> Bars);

/// <summary>
/// The guitar's chart as it is printed (the owner's approved board 13), after the song sheets they already use: each chord
/// over the word it lands on, the chorus set in, and bars where nobody sings. A chorus that comes back with the same words
/// and chords is named in its place; one that comes back changed is a chorus of its own and printed in full.
/// </summary>
public static class LeadSheet
{
    private const string Chorus = "Chorus";

    public static IReadOnlyList<LeadSection> Of(SongChart chart, Lyrics words)
    {
        var grids = BarGrid.Of(chart);
        var sheet = new List<LeadSection>();
        var choruses = new List<(string Said, string Name)>();
        var (last, times) = (string.Empty, 0);
        foreach (var sung in SungLines.Find(chart, words))
        {
            var section = chart.Sections[sung.Section];
            var lines = sung.Lines.Select(line => Line(chart, line)).ToList();
            var bars = lines.Count > 0 ? [] : Bars(chart, grids[sung.Section], ChartPart.Guitar);
            var printed = new LeadSection(section.Name, section.Kind == SectionKind.Chorus, lines, bars);
            if (!printed.Inset)
            {
                (last, times) = (string.Empty, 0);
                sheet.Add(printed);
                continue;
            }

            var said = Said(printed);
            if (choruses.Find(known => known.Said == said) is not { Name: { } name })
            {
                (last, times) = (string.Empty, 0);
                choruses.Add((said, section.Name == Chorus ? $"{Chorus} {choruses.Count + 1}" : section.Name));
                sheet.Add(printed with { Name = choruses[^1].Name });
                continue;
            }

            if (name == last)
            {
                sheet.RemoveAt(sheet.Count - 1);
            }
            times = name == last ? times + 1 : 1;
            last = name;
            sheet.Add(new LeadSection($"{name} again{(times == 1 ? string.Empty : $", {Quantities.Times(times)}")}", true, [], []));
        }
        return sheet;
    }

    private static LeadLine Line(SongChart chart, SungLine line) => new(
    [
        .. line.Pieces.Select(piece => new LeadPiece(piece.Chord is { } at ? Name(chart, at) : string.Empty, Words(piece.Text)))
            .Where(piece => piece.Chord.Length > 0 || piece.Text.Length > 0),
    ]);

    // Without the signs some lyrics mark music with, which no face here holds.
    private static string Words(string text) =>
        string.Join(' ', text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(word => word.Any(letter => char.IsLetterOrDigit(letter) || char.IsPunctuation(letter))));

    /// <summary>What each bar of a section holds, four to a line, as the instrument reads it.</summary>
    public static List<IReadOnlyList<string>> Bars(SongChart chart, BarGrid grid, ChartPart part) =>
        [.. grid.Rows.Select(row => (IReadOnlyList<string>)[.. row.Select(bar => bar.Blank ? ChartPages.BarNotHeard : string.Join(' ', bar.Chords.Select(at => Name(chart, at, part))))])];

    private static string Name(SongChart chart, int at, ChartPart part = ChartPart.Guitar) => ChartPages.Name(chart, part, chart.Chords[at].Chord);

    // What is sung and played, leaving out which word each chord fell on: the words are timed only by the line, so that shifts
    // by a word from one time through to the next with nothing changed.
    private static string Said(LeadSection section) => string.Join('\n',
        SectionFinder.Folded(string.Join(' ', section.Lines.SelectMany(line => line.Pieces).Select(piece => piece.Text))),
        string.Join(' ', section.Lines.SelectMany(line => line.Pieces).Select(piece => piece.Chord).Where(chord => chord.Length > 0)),
        string.Join('|', section.Bars.SelectMany(line => line)));
}
