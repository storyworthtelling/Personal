namespace Codex.Domain.Charts;

/// <summary>What the owner puts right on a chart. Each gives a new chart, so the old one is the undo.</summary>
public static class ChartEdits
{
    /// <summary>
    /// Puts <paramref name="chord"/> where <paramref name="index"/> sounds in a bar, and everywhere the same bar comes back:
    /// the same bar of every verse, chorus or part like this one, wherever Score heard the same chord there. Choosing what
    /// is already there says it is right.
    /// </summary>
    public static SongChart Fix(SongChart chart, int bar, int index, Chord chord)
    {
        var old = chart.Chords[index];
        var (from, until) = InTheBar(chart, bar, old);
        foreach (var start in SameBars(chart, bar).Select(other => (other - bar) * chart.Grid.BeatsInBar))
        {
            var there = chart.Chords.FirstOrDefault(placed => placed.Beat <= from + start && placed.End > from + start);
            if (there is null || there.Chord != old.Chord)
            {
                continue;
            }

            chart = there.Chord == chord
                ? chart with { Chords = [.. chart.Chords.Select(placed => placed == there ? placed with { Sure = true } : placed)] }
                : Put(chart, from + start, Math.Min(until + start, there.End), chord, there);
        }
        return chart;
    }

    /// <summary>Fills in a bar Score couldn't hear.</summary>
    public static SongChart Fill(SongChart chart, int bar, Chord chord) =>
        Put(chart, bar * chart.Grid.BeatsInBar, (bar + 1) * chart.Grid.BeatsInBar, chord, null) with
        {
            BlankBars = [.. chart.BlankBars.Where(blank => blank != bar)],
        };

    /// <summary>Moves a chord along the words, leaving the beat it is played on alone.</summary>
    public static SongChart MoveWords(SongChart chart, int index, int words) => chart with
    {
        Chords = [.. chart.Chords.Select((placed, at) => at == index ? placed with { WordsLater = placed.WordsLater + words } : placed)],
    };

    /// <summary>Renames one section; a name that says what kind of section it is makes it that kind.</summary>
    public static SongChart Rename(SongChart chart, int section, string name)
    {
        var said = name.Trim();
        return said.Length == 0 ? chart : chart with
        {
            Sections = [.. chart.Sections.Select((old, at) => at == section ? old with { Name = said, Kind = KindOf(said) ?? old.Kind } : old)],
        };
    }

    /// <summary>The part of a chord that falls in one bar, in beats.</summary>
    public static (int From, int Until) InTheBar(SongChart chart, int bar, PlacedChord chord) => (
        Math.Max(chord.Beat, bar * chart.Grid.BeatsInBar),
        Math.Min(chord.End, (bar + 1) * chart.Grid.BeatsInBar));

    private static SectionKind? KindOf(string name) =>
        Enum.GetValues<SectionKind>().Where(kind => kind != SectionKind.Part && name.StartsWith(kind.ToString(), StringComparison.OrdinalIgnoreCase))
            .Select(kind => (SectionKind?)kind).FirstOrDefault();

    private static List<int> SameBars(SongChart chart, int bar)
    {
        var own = chart.Sections.FirstOrDefault(section => Has(section, bar));
        return own is null
            ? [bar]
            : [.. chart.Sections.Where(section => Alike(section, own) && bar - own.Bar < section.Bars).Select(section => section.Bar + bar - own.Bar)];
    }

    private static bool Has(ChartSection section, int bar) => bar >= section.Bar && bar < section.Bar + section.Bars;

    private static bool Alike(ChartSection a, ChartSection b) =>
        a.Kind == b.Kind && (a.Kind is SectionKind.Verse or SectionKind.Chorus || a.Name == b.Name);

    // Clears the beats, lays the chord there, and joins it to a neighbor that is the same chord.
    private static SongChart Put(SongChart chart, int from, int until, Chord chord, PlacedChord? heard)
    {
        var chords = new List<PlacedChord>();
        foreach (var placed in chart.Chords)
        {
            if (placed.Beat < from)
            {
                chords.Add(placed with { Beats = Math.Min(placed.End, from) - placed.Beat });
            }
            if (placed.End > until)
            {
                var start = Math.Max(placed.Beat, until);
                chords.Add(start == placed.Beat ? placed : placed with { Beat = start, Beats = placed.End - start, WordsLater = 0 });
            }
        }

        IReadOnlyList<Chord> others = heard is null ? [] : [.. heard.Others.Prepend(heard.Chord).Where(other => other != chord).Distinct()];
        chords.Add(new PlacedChord(from, until - from, chord, true, others, Yours: true, WordsLater: heard?.Beat == from ? heard.WordsLater : 0));

        var joined = new List<PlacedChord>();
        foreach (var placed in chords.OrderBy(placed => placed.Beat))
        {
            if (joined.Count > 0 && joined[^1].End == placed.Beat && joined[^1].Chord == placed.Chord && (joined[^1].Yours || placed.Yours))
            {
                joined[^1] = joined[^1] with { Beats = joined[^1].Beats + placed.Beats, Sure = joined[^1].Sure && placed.Sure };
            }
            else
            {
                joined.Add(placed);
            }
        }
        return chart with { Chords = joined };
    }
}
