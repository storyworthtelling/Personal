using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>One step of the list the band moves down: a chord with the words sung to it, or a line of bars where nobody sings.</summary>
/// <param name="At">When it comes, in seconds, which is where a tap on it goes.</param>
/// <param name="Section">The section's name, over the first line of a stretch shown as bars.</param>
/// <param name="Name">The chord as the instrument reads it, or null when the one before is still held.</param>
/// <param name="Bars">The bars, or none for a chord over words.</param>
public sealed record FollowRow(double At, string? Section, string? Name, string Text, IReadOnlyList<BarCell> Bars);

/// <summary>Where the song is.</summary>
/// <param name="Row">The row being played, or -1 before the first.</param>
/// <param name="Beat">The beat of the bar, from 0.</param>
/// <param name="Chord">Which of the chart's chords sounds, if one does.</param>
/// <param name="Started">False until the first beat.</param>
public readonly record struct FollowMoment(int Row, int Bar, int Beat, int? Chord, bool Started);

/// <summary>The chord being played, large.</summary>
/// <param name="Position">Its keys, on a page read from a keyboard.</param>
/// <param name="Shape">Its shape, on the guitar's.</param>
public sealed record FollowCard(string Label, string Name, string Line, IReadOnlyList<int>? Position = null, GuitarShape? Shape = null);

/// <summary>A chart set to follow the song as it plays (the approved board 5), for the instrument last read for.</summary>
public sealed class FollowAlong
{
    private readonly ChartPart part;
    private readonly string label;
    private readonly Dictionary<Chord, IReadOnlyList<int>> positions;

    private FollowAlong(SongChart chart, ChartPart part, bool moved, IReadOnlyList<FollowRow> rows)
    {
        (Chart, this.part, Rows) = (chart, part, rows);
        label = moved ? ChartPages.NowAsRecorded : ChartPages.Now;
        var used = ChartPages.Used(chart);
        positions = used.Zip(PianoHands.Positions(used)).ToDictionary(pair => pair.First, pair => pair.Second);
    }

    /// <summary>The chart as it is followed, in the recording's own key.</summary>
    public SongChart Chart { get; }

    public IReadOnlyList<FollowRow> Rows { get; }

    public static FollowAlong Of(SongChart chart, Lyrics words, ChartPart part)
    {
        var recorded = ChartPages.AsRecorded(chart);
        recorded = SectionFinder.Named(recorded, words) ?? recorded;
        return new FollowAlong(recorded, part, chart.Moved != 0, RowsOf(recorded, words, part));
    }

    public FollowMoment At(double time)
    {
        var beat = Chart.Grid.BeatAt(time);
        if (beat < 0)
        {
            return new FollowMoment(-1, -1, 0, null, false);
        }

        var row = -1;
        while (row + 1 < Rows.Count && Rows[row + 1].At <= time + BeatGrid.AHair)
        {
            row++;
        }
        var chord = Enumerable.Range(0, Chart.Chords.Count).Where(at => Chart.Chords[at].Beat <= beat && Chart.Chords[at].End > beat).Select(at => (int?)at).LastOrDefault();
        return new FollowMoment(row, beat / Chart.Grid.BeatsInBar, beat % Chart.Grid.BeatsInBar, chord, true);
    }

    public FollowCard Card(FollowMoment now)
    {
        if (now.Started && Chart.IsBlank(now.Bar))
        {
            return new FollowCard(label, ChartPages.BarNotHeard, string.Empty);
        }

        var placed = !now.Started ? Chart.Chords.MinBy(first => first.Beat) : now.Chord is { } at ? Chart.Chords[at] : null;
        var says = now.Started ? label : ChartPages.FirstChord;
        if (placed is null)
        {
            return new FollowCard(says, ChartPages.NoChord, string.Empty);
        }

        var chord = placed.Chord;
        var name = ChartPages.Name(Chart, part, chord);
        if (part == ChartPart.Guitar)
        {
            var capo = ChartPages.CapoOf(Chart);
            return new FollowCard(says, name, ChartPages.CapoHeading(capo), Shape: GuitarShapes.For(chord.Moved(-capo)));
        }

        var by = ChartPages.Shift(Chart, part);
        var reads = part is ChartPart.Piano or ChartPart.Singing;
        var position = reads ? positions[chord] : PianoHands.Positions([chord.Moved(by)])[0];
        return new FollowCard(says, name, ChartPages.Notes(chord.Moved(by), Chart.Key.Moved(by), position), reads ? position : null);
    }

    /// <summary>What a bar's cell says: its chords, or that it wasn't heard.</summary>
    public string NamesIn(BarCell bar) =>
        bar.Blank ? ChartPages.BarNotHeard : string.Join(' ', bar.Chords.Select(at => ChartPages.Name(Chart, part, Chart.Chords[at].Chord)));

    private static List<FollowRow> RowsOf(SongChart chart, Lyrics words, ChartPart part)
    {
        var rows = new List<FollowRow>();
        var grids = BarGrid.Of(chart);
        foreach (var sung in SungLines.Find(chart, words))
        {
            var section = chart.Sections[sung.Section];
            if (sung.Lines.Count == 0)
            {
                rows.AddRange(grids[sung.Section].Rows.Select((bars, line) =>
                    new FollowRow(chart.Grid.BarStart(bars[0].Bar), line == 0 ? section.Name : null, null, string.Empty, bars)));
                continue;
            }

            foreach (var line in sung.Lines)
            {
                rows.AddRange(line.Pieces.Select(piece => piece.Chord is { } at
                    ? new FollowRow(chart.Grid.TimeAt(Math.Max(chart.Chords[at].Beat, section.Bar * chart.Grid.BeatsInBar)), null, ChartPages.Name(chart, part, chart.Chords[at].Chord), piece.Text, [])
                    : new FollowRow(line.From, null, null, piece.Text, [])));
            }
        }

        // A chord the owner moved along the words can leave a row a little ahead of the one after it.
        for (var at = 1; at < rows.Count; at++)
        {
            rows[at] = rows[at] with { At = Math.Max(rows[at].At, rows[at - 1].At) };
        }
        return rows;
    }
}
