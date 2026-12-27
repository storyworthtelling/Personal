namespace Codex.Domain.Charts;

/// <summary>One section of a sketch.</summary>
/// <param name="Section">Its place among the chart's sections.</param>
/// <param name="Music">The tune over the bass and the chords, or null where no tune stands out, which is shown as bars.</param>
public sealed record SketchSection(int Section, WrittenScore? Music);

/// <summary>
/// A piece for more players than a piano can stand in for (the owner's approved board 15): the main tune, the chords and the
/// bass, said plainly to be a sketch rather than passed off as the score.
/// </summary>
public static class Sketch
{
    public const string Heading = "This is a sketch.";
    public const string Why = "Too many instruments to write every note. Here are the main tune, the chords and the bass.";

    private const double EnoughTune = 0.5; // of a section's bars
    private const int LowestBass = 33;
    private const int HighestBass = 49;
    private const int ChordFloor = 50; // the D below middle C, where the left hand's chords sit

    public static bool Is(SongChart chart) => chart.Piece == PieceKind.Ensemble;

    public static IReadOnlyList<SketchSection> Of(SongChart chart)
    {
        var whole = ScoreParts.Sketch(chart);
        var length = chart.Grid.BeatsInBar * LineNote.StepsInABeat;
        return
        [
            .. chart.Sections.Select((section, at) =>
            {
                var tuned = Enumerable.Range(section.Bar, section.Bars)
                    .Count(bar => !chart.IsBlank(bar) && chart.Melody.Any(note => note.Step < (bar + 1) * length && note.End > bar * length));
                return new SketchSection(at, tuned < section.Bars * EnoughTune ? null
                    : whole with { FirstBar = section.Bar, Bars = [.. whole.Bars.Skip(section.Bar).Take(section.Bars)] });
            }),
        ];
    }

    /// <summary>The left hand: the bass as each chord comes, and the rest of the chord halfway through it.</summary>
    internal static IReadOnlyList<StruckNotes> LeftHand(SongChart chart)
    {
        var struck = new List<StruckNotes>();
        foreach (var placed in chart.Chords.OrderBy(chord => chord.Beat))
        {
            // Struck again in every bar it is held through.
            for (var beat = placed.Beat; beat < placed.End;)
            {
                var bar = beat / chart.Grid.BeatsInBar;
                var until = Math.Min(placed.End, (bar + 1) * chart.Grid.BeatsInBar);
                if (!chart.IsBlank(bar))
                {
                    Strike(beat * LineNote.StepsInABeat, until * LineNote.StepsInABeat, placed.Chord);
                }
                beat = until;
            }
        }
        return struck;

        void Strike(int from, int until, Chord chord)
        {
            var heard = chart.Bass.Where(note => note.Step >= from && note.Step < until).Select(note => (int?)note.Pitch).FirstOrDefault();
            var bass = Within(heard ?? chord.Lowest, LowestBass, HighestBass);
            List<int> above = [.. chord.Steps.Select(step => (chord.Root + step) % 12).Where(note => note != bass % 12).Select(note => Within(note, ChordFloor, int.MaxValue)).Order()];
            var beats = (until - from) / LineNote.StepsInABeat;
            if (beats < 2)
            {
                struck.Add(new StruckNotes(from, until - from, [bass, .. above]));
                return;
            }

            var half = from + (beats / 2 * LineNote.StepsInABeat);
            struck.Add(new StruckNotes(from, half - from, [bass]));
            struck.Add(new StruckNotes(half, until - half, above));
        }
    }

    private static int Within(int pitch, int lowest, int highest)
    {
        while (pitch < lowest)
        {
            pitch += 12;
        }
        while (pitch > highest)
        {
            pitch -= 12;
        }
        return pitch;
    }
}
