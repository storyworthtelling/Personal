using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>Writes a chart out as the parts people read: the bass line, the tune for alto and the piano score, all in the
/// key the owner moved it to.</summary>
public static class ScoreParts
{
    /// <summary>An alto sounds a major sixth below what it reads.</summary>
    public const int AltoReadsAbove = 9;

    /// <summary>The horn's own notes, as they are written: B flat below the staff to the F above it.</summary>
    public const int LowestOnAlto = 58;
    public const int HighestOnAlto = 89;

    private const int Octave = 12;
    private const int LowestOnBass = 40; // its open E, written an octave above how it sounds
    private const double MissedSyllable = 1.5; // beats: how far off a note may be before a word goes without one

    public static WrittenScore Bass(SongChart chart)
    {
        var line = ScoreScribe.Tidied(chart.Bass);
        var pitches = line.Select(note =>
        {
            var written = note.Pitch + chart.Moved + Octave;
            return written < LowestOnBass ? written + Octave : written;
        }).ToList();
        return Single(chart, Clef.Bass, ChartPart.Bass, line, pitches);
    }

    public static WrittenScore Alto(SongChart chart)
    {
        var line = ScoreScribe.Tidied(chart.Melody);
        return Single(chart, Clef.Treble, ChartPart.AltoSax, line, OntoTheHorn([.. line.Select(note => note.Pitch + ChartPages.Shift(chart, ChartPart.AltoSax))]));
    }

    /// <summary>The tune by whole octaves to where most of it is on the horn, then any note still off it on its own.</summary>
    public static IReadOnlyList<int> OntoTheHorn(IReadOnlyList<int> pitches)
    {
        var by = new[] { 0, -Octave, Octave, -2 * Octave, 2 * Octave }
            .MinBy(octaves => (pitches.Count(pitch => pitch + octaves is < LowestOnAlto or > HighestOnAlto), Math.Abs(octaves)));
        return
        [
            .. pitches.Select(pitch =>
            {
                pitch += by;
                while (pitch > HighestOnAlto)
                {
                    pitch -= Octave;
                }
                while (pitch < LowestOnAlto)
                {
                    pitch += Octave;
                }
                return pitch;
            }),
        ];
    }

    /// <summary>As much of what was heard as two hands can play, with the words under the tune when there are timed ones.</summary>
    public static WrittenScore Piano(SongChart chart, Lyrics words)
    {
        var key = chart.PlayedKey;
        var melody = ScoreScribe.Tidied(chart.Melody);
        var hands = PianoArranger.Arrange(chart.Notes, melody, chart.Bass, chart.Grid);
        var (tune, under, left) = (Voice(hands.Tune), Voice(hands.Under), Voice(hands.Left));
        return Written(chart, ChartPart.Piano, [Clef.Treble, Clef.Bass], bar =>
            [under[bar].All(chord => chord.IsRest) ? [tune[bar]] : [tune[bar], under[bar]], [left[bar]]], Sung(chart, melody, words));

        IReadOnlyList<IReadOnlyList<WrittenChord>> Voice(IReadOnlyList<StruckNotes> notes) => ScoreScribe.Voice(
            [.. notes.Select(note => note with { Pitches = [.. note.Pitches.Select(pitch => pitch + chart.Moved)] })], key, chart.Grid.BeatsInBar, chart.Grid.Bars);
    }

    /// <summary>The tune, with the bass and the chords under it: what a sketch of many players holds.</summary>
    internal static WrittenScore Sketch(SongChart chart)
    {
        var tune = Voice([.. ScoreScribe.Tidied(chart.Melody).Select(note => new StruckNotes(note.Step, note.Steps, [note.Pitch]))]);
        var left = Voice(Charts.Sketch.LeftHand(chart));
        return Written(chart, ChartPart.Piano, [Clef.Treble, Clef.Bass], bar => [[tune[bar]], [left[bar]]], []);

        IReadOnlyList<IReadOnlyList<WrittenChord>> Voice(IReadOnlyList<StruckNotes> notes) => ScoreScribe.Voice(
            [.. notes.Select(note => note with { Pitches = [.. note.Pitches.Select(pitch => pitch + chart.Moved)] })], chart.PlayedKey, chart.Grid.BeatsInBar, chart.Grid.Bars);
    }

    private static WrittenScore Single(SongChart chart, Clef clef, ChartPart part, IReadOnlyList<LineNote> line, IReadOnlyList<int> pitches)
    {
        var voice = ScoreScribe.Voice([.. line.Select((note, at) => new StruckNotes(note.Step, note.Steps, [pitches[at]]))],
            chart.Key.Moved(ChartPages.Shift(chart, part)), chart.Grid.BeatsInBar, chart.Grid.Bars);
        return Written(chart, part, [clef], bar => [[voice[bar]]], []);
    }

    private static WrittenScore Written(
        SongChart chart, ChartPart part, IReadOnlyList<Clef> clefs, Func<int, IReadOnlyList<IReadOnlyList<IReadOnlyList<WrittenChord>>>> staves,
        IReadOnlyList<WrittenSyllable> words)
    {
        var key = chart.Key.Moved(ChartPages.Shift(chart, part));
        var length = chart.Grid.BeatsInBar * LineNote.StepsInABeat;
        var names = chart.Chords.OrderBy(chord => chord.Beat).Select(chord => (Step: chord.Beat * LineNote.StepsInABeat, Name: ChartPages.Name(chart, part, chord.Chord)))
            .ToLookup(name => name.Step / length);
        var sung = words.ToLookup(word => word.Step / length);
        return new WrittenScore(clefs, key, chart.Grid.BeatsInBar,
        [
            .. Enumerable.Range(0, chart.Grid.Bars).Select(bar => new WrittenBar(
                [.. staves(bar).Select(voices => ScoreScribe.Marked(voices, key))],
                [.. names[bar].Where(_ => !chart.IsBlank(bar)).Select(name => (name.Step - (bar * length), name.Name))],
                [.. sung[bar].Select(word => word with { Step = word.Step - (bar * length) })],
                chart.IsBlank(bar))),
        ]);
    }

    /// <summary>Each syllable on the note of the tune it is nearest, in order; one with no note near it stands where it is sung.</summary>
    private static List<WrittenSyllable> Sung(SongChart chart, IReadOnlyList<LineNote> melody, Lyrics words)
    {
        var sung = new List<WrittenSyllable>();
        var last = -1;
        var end = chart.Grid.Bars * chart.Grid.BeatsInBar * LineNote.StepsInABeat;
        foreach (var line in SungLines.Sung(chart, words))
        {
            var places = line.Select(part => chart.Grid.PlaceOf(part.At) * LineNote.StepsInABeat).ToList();
            var near = MissedSyllable * LineNote.StepsInABeat;
            var notes = melody.Where(note => note.Step > last && note.Step >= places[0] - near && note.Step <= places[^1] + near).Select(note => note.Step).ToList();
            var on = OnNotes(places, notes, near);
            for (var at = 0; at < line.Count; at++)
            {
                last = Math.Max(last + 1, on[at] ?? (int)Math.Round(places[at]));
                if (last < end)
                {
                    sung.Add(new WrittenSyllable(last, line[at].Text, line[at].GoesOn));
                }
            }
        }
        return sung;
    }

    // The words are timed only by the line, so how fast they are sung is whatever fits the tune best.
    private static int?[] OnNotes(List<double> places, List<int> notes, double miss) =>
        Enumerable.Range(0, 11).Select(step => 0.6 + (step * 0.05))
            .Select(pace => Matched([.. places.Select(place => places[0] + ((place - places[0]) * pace))], notes, miss, places[^1]))
            .MinBy(match => match.Cost).On;

    // The matching in order that moves the syllables least. Going without a note costs as much as moving a beat and a half, and
    // leaving a note of the tune unsung a third of that, since most notes of a line have a syllable.
    private static (double Cost, int?[] On) Matched(List<double> places, List<int> notes, double miss, double end)
    {
        var cost = new double[places.Count + 1, notes.Count + 1];
        for (var i = 1; i <= places.Count; i++)
        {
            cost[i, 0] = i * miss;
        }
        for (var j = 1; j <= notes.Count; j++)
        {
            cost[0, j] = cost[0, j - 1] + Unsung(j);
            for (var i = 1; i <= places.Count; i++)
            {
                cost[i, j] = Math.Min(Math.Min(cost[i, j - 1] + Unsung(j), cost[i - 1, j] + miss), cost[i - 1, j - 1] + Math.Abs(places[i - 1] - notes[j - 1]));
            }
        }

        var on = new int?[places.Count];
        for (var (i, j) = (places.Count, notes.Count); i > 0 && j > 0;)
        {
            if (cost[i, j] == cost[i, j - 1] + Unsung(j))
            {
                j--;
            }
            else if (cost[i, j] == cost[i - 1, j] + miss)
            {
                i--;
            }
            else
            {
                on[--i] = notes[--j];
            }
        }
        return (cost[places.Count, notes.Count], on);

        // A note outside the line belongs to nobody's words.
        double Unsung(int note) => notes[note - 1] < places[0] - (miss / 2) || notes[note - 1] > end + (miss / 2) ? 0 : miss / 3;
    }
}
