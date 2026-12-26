namespace Codex.Domain.Charts;

/// <summary>A chord where it falls in the song.</summary>
/// <param name="Beat">The beat it starts on, counted from the start.</param>
/// <param name="Sure">False when another chord fits what was heard nearly as well.</param>
/// <param name="Others">The next likeliest, likeliest first.</param>
/// <param name="Yours">The owner put it in, so Score didn't hear it.</param>
/// <param name="WordsLater">How many words the owner moved it along the line; earlier is negative.</param>
public sealed record PlacedChord(
    int Beat, int Beats, Chord Chord, bool Sure, IReadOnlyList<Chord> Others, bool Yours = false, int WordsLater = 0)
{
    public int End => Beat + Beats;
}

/// <summary>
/// Works out the chords from the notes heard. Each beat is weighed against every major, minor and diminished chord, by how
/// much of what sounds belongs to it and what the bass is on; then the run of chords that fits best overall is kept, where
/// changing costs little at the start of a bar, more halfway and most between. Sevenths, suspensions and a bass other than
/// the root are read afterward, off all the notes the chord lasts for.
/// </summary>
public static class ChordFinder
{
    private const double BassMatters = 0.35;
    private const double ThirdInTheBass = 0.2;
    private const double FifthInTheBass = 0.1;
    private const double InKey = 0.06;
    private const double AtTheBar = 0.07;
    private const double Halfway = 0.45;
    private const double Between = 0.9;
    private const double CloseCall = 0.09;
    private const int BassBelow = 52;

    private static readonly double[] MajorShape = [6.35, 2.23, 3.48, 2.33, 4.38, 4.09, 2.52, 5.19, 2.39, 3.66, 2.29, 2.88];
    private static readonly double[] MinorShape = [6.33, 2.68, 3.52, 5.38, 2.60, 3.53, 2.54, 4.75, 3.98, 2.69, 3.34, 3.17];

    private static readonly Chord[] Triads =
    [
        .. from kind in new[] { ChordKind.Major, ChordKind.Minor, ChordKind.Diminished }
           from root in Enumerable.Range(0, 12)
           select new Chord(root, kind),
    ];

    public static (MusicKey Key, IReadOnlyList<PlacedChord> Chords) Find(IReadOnlyList<HeardNote> notes, BeatGrid grid)
    {
        var beats = Beats(notes, grid);
        var key = KeyOf(beats, []);
        var fits = beats.Select(beat => Fit(beat, key)).ToArray();
        var path = BestRun(fits, beats, grid.BeatsInBar);
        var chords = Joined(path, beats, fits, grid.BeatsInBar);
        return (KeyOf(beats, chords), chords);
    }

    /// <summary>What sounds through one beat, by pitch class: all of it, and the bass alone.</summary>
    private sealed class Heard
    {
        public readonly double[] All = new double[12];
        public readonly double[] Low = new double[12];
        public bool Silent;

        public void Add(Heard other)
        {
            for (var i = 0; i < 12; i++)
            {
                All[i] += other.All[i];
                Low[i] += other.Low[i];
            }
        }
    }

    private static Heard[] Beats(IReadOnlyList<HeardNote> notes, BeatGrid grid)
    {
        var beats = Enumerable.Range(0, grid.Beats.Count - 1).Select(_ => new Heard()).ToArray();
        foreach (var note in notes)
        {
            var (from, to) = (grid.PlaceOf(note.Start), grid.PlaceOf(note.End));
            if (Math.Abs(from - Math.Round(from)) < 0.12)
            {
                from = Math.Round(from); // a note struck a hair early belongs to the beat it was meant for
            }
            for (var beat = Math.Max(0, (int)from); beat < beats.Length && beat < to; beat++)
            {
                var share = Math.Min(to, beat + 1) - Math.Max(from, beat);
                if (share < 0.08)
                {
                    continue;
                }

                var weight = note.Loudness * Math.Sqrt(share);
                beats[beat].All[note.PitchClass] += weight * (note.Pitch < 72 ? 1 : 0.5);
                if (note.Pitch < BassBelow)
                {
                    beats[beat].Low[note.PitchClass] += weight * (from >= beat && from < beat + 0.2 ? 1.6 : 1);
                }
            }
        }

        var usual = beats.Select(beat => beat.All.Sum()).Order().ElementAt(beats.Length / 2);
        foreach (var beat in beats)
        {
            beat.Silent = beat.All.Sum() <= usual * 0.06;
        }
        return beats;
    }

    private static double[] Fit(Heard heard, MusicKey key)
    {
        var evened = heard.All.Select(Math.Sqrt).ToArray(); // so one loud note doesn't outvote a chord
        var size = Math.Sqrt(evened.Sum(value => value * value)) + 1e-9;
        var low = heard.Low.Sum() + 1e-9;
        return
        [
            .. Triads.Select(chord =>
                (chord.Steps.Sum(step => evened[(chord.Root + step) % 12]) / size / Math.Sqrt(3))
                + (BassMatters * heard.Low[chord.Root] / low)
                + (ThirdInTheBass * heard.Low[(chord.Root + chord.Steps[1]) % 12] / low)
                + (FifthInTheBass * heard.Low[(chord.Root + chord.Steps[2]) % 12] / low)
                + (chord.Steps.All(step => key.Holds((chord.Root + step) % 12)) ? InKey : 0)
                - (chord.Kind == ChordKind.Diminished ? 0.05 : 0)),
        ];
    }

    private static int[] BestRun(double[][] fits, Heard[] beats, int beatsInBar)
    {
        var total = new double[Triads.Length];
        var from = new int[fits.Length][];
        for (var beat = 0; beat < fits.Length; beat++)
        {
            from[beat] = new int[Triads.Length];
            var best = Array.IndexOf(total, total.Max());
            var change = total[best] - (beat == 0 ? 0 : Cost(beat, beatsInBar));
            var next = new double[Triads.Length];
            for (var chord = 0; chord < Triads.Length; chord++)
            {
                from[beat][chord] = total[chord] >= change ? chord : best;
                next[chord] = Math.Max(total[chord], change) + (beats[beat].Silent ? 0 : fits[beat][chord]);
            }
            total = next;
        }

        var path = new int[fits.Length];
        var at = Array.IndexOf(total, total.Max());
        for (var beat = fits.Length - 1; beat >= 0; beat--)
        {
            path[beat] = at;
            at = from[beat][at];
        }
        return path;
    }

    private static double Cost(int beat, int beatsInBar) =>
        beat % beatsInBar == 0 ? AtTheBar : beatsInBar == 4 && beat % 4 == 2 ? Halfway : Between;

    private static List<PlacedChord> Joined(int[] path, Heard[] beats, double[][] fits, int beatsInBar)
    {
        var chords = new List<PlacedChord>();
        for (var start = 0; start < path.Length;)
        {
            if (beats[start].Silent)
            {
                start++;
                continue;
            }

            // A bar at a time, so a chord that gains its seventh in the second bar says so there.
            var end = start + 1;
            while (end < path.Length && path[end] == path[start] && end % beatsInBar != 0 && !beats[end].Silent)
            {
                end++;
            }

            var heard = new Heard();
            var fit = new double[Triads.Length];
            for (var beat = start; beat < end; beat++)
            {
                heard.Add(beats[beat]);
                for (var i = 0; i < fit.Length; i++)
                {
                    fit[i] += fits[beat][i] / (end - start);
                }
            }

            var others = Enumerable.Range(0, Triads.Length).Where(i => i != path[start]).OrderByDescending(i => fit[i]).Take(3).ToList();
            var placed = new PlacedChord(start, end - start, Dressed(Triads[path[start]], heard),
                fit[path[start]] - fit[others[0]] > CloseCall, [.. others.Select(i => Dressed(Triads[i], heard))]);

            if (chords.Count > 0 && chords[^1] is var last && last.Chord == placed.Chord && last.Beat + last.Beats == start)
            {
                chords[^1] = last with { Beats = last.Beats + placed.Beats, Sure = last.Sure && placed.Sure };
            }
            else
            {
                chords.Add(placed);
            }
            start = end;
        }
        return chords;
    }

    // The seventh, the suspension and the bass, off everything heard while the chord lasts.
    private static Chord Dressed(Chord triad, Heard heard)
    {
        double On(int step) => heard.All[(triad.Root + step) % 12];
        var usual = triad.Steps.Select(On).Order().Take(2).Average(); // the bass and the tune swell the third
        var third = On(triad.Kind == ChordKind.Major ? 4 : 3);
        var kind = triad.Kind;
        if (kind != ChordKind.Diminished && On(5) > 0.6 * On(7) && On(5) > 2.5 * third)
        {
            kind = ChordKind.Suspended4;
        }
        else if (kind == ChordKind.Major && On(11) > 0.88 * usual && On(11) > On(10))
        {
            kind = ChordKind.Major7;
        }
        else if (kind is ChordKind.Major or ChordKind.Minor && On(10) > 0.7 * usual)
        {
            kind = kind == ChordKind.Major ? ChordKind.Dominant7 : ChordKind.Minor7;
        }

        var chord = new Chord(triad.Root, kind);
        var lowest = Array.IndexOf(heard.Low, heard.Low.Max());

        // A player often drops to the fifth in passing, so that one has to hold nearly the whole chord.
        var enough = lowest == (triad.Root + triad.Steps[2]) % 12 ? 0.8 : 0.6;
        var held = heard.Low.Sum() > 0 && heard.Low[lowest] > enough * heard.Low.Sum();
        return held && lowest != chord.Root && chord.Steps.Contains(Spelling.Wrap(lowest - chord.Root, 12)) ? chord with { Bass = lowest } : chord;
    }

    // How the notes fall across the scale, and, once the chords are known, how many belong and where it starts and comes to rest.
    private static MusicKey KeyOf(Heard[] beats, IReadOnlyList<PlacedChord> chords)
    {
        var all = new Heard();
        foreach (var beat in beats)
        {
            all.Add(beat);
        }
        var heard = all.All.Zip(all.Low, (any, low) => any + low).ToArray();
        var length = Math.Max(1, chords.Sum(chord => chord.Beats));

        return (from minor in new[] { false, true }
                from tonic in Enumerable.Range(0, 12)
                let key = new MusicKey(tonic, minor)
                let home = new Chord(tonic, minor ? ChordKind.Minor : ChordKind.Major)
                let belongs = (double)chords.Where(chord => Belongs(chord.Chord.Triad, key)).Sum(chord => chord.Beats) / length
                let athome = (double)chords.Where(chord => chord.Chord.Triad == home).Sum(chord => chord.Beats) / length
                let ends = chords.Count == 0 ? 0 : (chords[0].Chord.Triad == home ? 0.15 : 0) + (chords[^1].Chord.Triad == home ? 0.2 : 0)
                orderby Alike(heard, minor ? MinorShape : MajorShape, tonic) + (0.8 * belongs) + (0.5 * athome) + ends descending
                select key).First();
    }

    private static bool Belongs(Chord triad, MusicKey key) =>
        triad.Steps.All(step => key.Holds((triad.Root + step) % 12));

    private static double Alike(double[] heard, double[] shape, int tonic)
    {
        var (mean, shapeMean) = (heard.Average(), shape.Average());
        var (dot, first, second) = (0.0, 0.0, 0.0);
        for (var i = 0; i < 12; i++)
        {
            var (a, b) = (heard[(tonic + i) % 12] - mean, shape[i] - shapeMean);
            dot += a * b;
            first += a * a;
            second += b * b;
        }
        return first == 0 ? 0 : dot / Math.Sqrt(first * second);
    }
}
