using Codex.Domain.Music;

namespace Codex.Domain.Charts;

/// <summary>
/// Where a song's beats fall, in seconds. The first is the start of a bar, and the last closes the last bar, so a bar is
/// always whole; a pickup sits at the end of the first.
/// </summary>
/// <param name="Steady">False when no beat could be heard, and the bars are only a ruler laid over the time.</param>
public sealed record BeatGrid(IReadOnlyList<double> Beats, int BeatsInBar, bool Steady = true)
{
    public int Bars => (Beats.Count - 1) / BeatsInBar;

    /// <summary>The tempo over the whole song.</summary>
    public double BeatsPerMinute => 60 * (Beats.Count - 1) / (Beats[^1] - Beats[0]);

    public double BarStart(int bar) => Beats[bar * BeatsInBar];

    /// <summary>A place in the beats (2.5 is halfway through the third) as a time; past either end the nearest beat's pace goes on.</summary>
    public double TimeAt(double place)
    {
        var beat = Math.Clamp((int)Math.Floor(place), 0, Beats.Count - 2);
        return Beats[beat] + ((place - beat) * (Beats[beat + 1] - Beats[beat]));
    }

    public double PlaceOf(double time)
    {
        var (low, high) = (0, Beats.Count - 2);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            (low, high) = Beats[middle] <= time ? (middle, high) : (low, middle - 1);
        }
        return low + ((time - Beats[low]) / (Beats[low + 1] - Beats[low]));
    }

    /// <summary>How early, in seconds, a player's clock may be and still have reached a beat.</summary>
    internal const double AHair = 0.02;

    /// <summary>The beat being played, or -1 before the first. The last one holds to the end.</summary>
    public int BeatAt(double time) => Math.Clamp((int)Math.Floor(PlaceOf(time + AHair)), -1, Math.Max(0, (Bars * BeatsInBar) - 1));
}

/// <summary>
/// Finds the beats and the bars. The tempo comes first (<see cref="TempoDetector"/>); then the run of beats that lands on
/// the most hits while keeping close to it, which follows a band that drifts; then the bars, which start where the chords
/// change and the bass is struck.
/// </summary>
public static class BeatFinder
{
    private const double Tightness = 100;
    private const double FastestCounted = 160;

    // A hit is seen when its first sound enters the window it is measured in, so its time is a little after the step's.
    private const double HitDelay = 0.03;

    private const double GuessedPace = 72;

    public static BeatGrid? Find(ReadOnlySpan<float> sound, int sampleRate, IReadOnlyList<HeardNote> notes) =>
        Bars(Beats(sound, sampleRate), notes);

    /// <summary>The beats heard in the sound itself, or null when it holds none steady enough to say.</summary>
    public static IReadOnlyList<double>? Beats(ReadOnlySpan<float> sound, int sampleRate) => Beats(TempoDetector.Hits(sound, sampleRate));

    /// <summary>
    /// The bars, from the beats and the notes. Strings and a soft piano have no hits to count, so with no beats the notes'
    /// own starts are tried, and failing those the bars are only a ruler, which <see cref="BeatGrid.Steady"/> says.
    /// </summary>
    public static BeatGrid? Bars(IReadOnlyList<double>? heard, IReadOnlyList<HeardNote> notes)
    {
        heard ??= Beats(Starts(notes));
        if (heard is null && notes.Count == 0)
        {
            return null;
        }

        var steady = heard is not null;
        var beats = heard is not null
            ? [.. heard]
            : Enumerable.Range(0, Math.Max(8, (int)((notes[^1].Start - notes[0].Start) * GuessedPace / 60) + 1))
                .Select(beat => notes[0].Start + (beat * 60 / GuessedPace)).ToList();
        var bpm = 60 * (beats.Count - 1) / (beats[^1] - beats[0]);
        var firstSound = notes.Count > 0 ? notes[0].Start : beats[0];
        var lastSound = notes.Count > 0 ? notes[^1].Start : beats[^1];
        beats = Reaching(beats, firstSound, lastSound);

        var changes = Changes(notes, beats);
        var (beatsInBar, first) = BestBar(changes);
        if (beatsInBar == 4 && bpm >= 110 && EveryOtherBarHolds(changes, first))
        {
            // The chords last twice as long as the bars counted: it was counted at double time.
            var kept = first % 2;
            beats = [.. beats.Where((_, beat) => beat % 2 == kept)];
            changes = Changes(notes, beats);
            (beatsInBar, first) = BestBar(changes);
        }

        return WholeBars(beats, beatsInBar, first, firstSound, lastSound) with { Steady = steady };
    }

    private static List<double>? Beats(double[] hits)
    {
        if (hits.Length < TempoDetector.StepsPerSecond * 4 || TempoDetector.ReadHits(hits) is not { } tempo)
        {
            return null;
        }

        var beats = Follow(hits, tempo.Bpm > FastestCounted ? tempo.Bpm / 2 : tempo.Bpm);
        return beats.Count < 4 ? null : beats;
    }

    private static double[] Starts(IReadOnlyList<HeardNote> notes)
    {
        var hits = new double[notes.Count == 0 ? 0 : (int)(notes[^1].Start * TempoDetector.StepsPerSecond) + 2];
        foreach (var note in notes)
        {
            hits[(int)Math.Max(0, (note.Start - HitDelay) * TempoDetector.StepsPerSecond)] += note.Loudness;
        }
        return hits;
    }

    // The run of beats scoring most: each lands on a hit, and is charged for how far it strays from the tempo.
    private static List<double> Follow(double[] hits, double bpm)
    {
        var period = TempoDetector.StepsPerSecond * 60 / bpm;
        var strength = Smoothed(hits, period / 32);
        var total = new double[hits.Length];
        var before = new int[hits.Length];
        var (near, far) = ((int)Math.Round(period / 2), (int)Math.Round(period * 2));

        for (var step = 0; step < hits.Length; step++)
        {
            var (best, from) = (0.0, -1);
            for (var gap = near; gap <= far && gap <= step; gap++)
            {
                var stray = Math.Log(gap / period);
                var score = total[step - gap] - (Tightness * stray * stray);
                if (score > best)
                {
                    (best, from) = (score, step - gap);
                }
            }
            total[step] = strength[step] + best;
            before[step] = from;
        }

        var last = Enumerable.Range(Math.Max(0, hits.Length - far), Math.Min(hits.Length, far)).MaxBy(step => total[step]);
        var beats = new List<double>();
        for (var step = last; step >= 0; step = before[step])
        {
            beats.Add(((double)step / TempoDetector.StepsPerSecond) + HitDelay);
        }
        beats.Reverse();
        return beats;
    }

    private static double[] Smoothed(double[] hits, double width)
    {
        var spread = Math.Sqrt(hits.Average(hit => hit * hit));
        var reach = (int)Math.Ceiling(width * 3);
        var smoothed = new double[hits.Length];
        for (var step = 0; step < hits.Length; step++)
        {
            for (var away = -reach; away <= reach; away++)
            {
                if (step + away >= 0 && step + away < hits.Length)
                {
                    smoothed[step] += hits[step + away] * Math.Exp(-0.5 * away * away / (width * width)) / spread;
                }
            }
        }
        return smoothed;
    }

    // Beats carried on at the pace of the nearest few, so a quiet opening or a last held chord is counted too.
    private static List<double> Reaching(List<double> beats, double from, double to)
    {
        var few = Math.Min(8, beats.Count - 1);
        var opening = (beats[few] - beats[0]) / few;
        var closing = (beats[^1] - beats[^(few + 1)]) / few;
        var reached = new List<double>(beats);
        while (reached[0] > from - (opening * 6))
        {
            reached.Insert(0, reached[0] - opening);
        }
        while (reached[^1] < to + (closing * 6))
        {
            reached.Add(reached[^1] + closing);
        }
        return reached;
    }

    // How much each beat sounds like the start of something: the harmony turns, and the bass is struck.
    private static double[] Changes(IReadOnlyList<HeardNote> notes, List<double> beats)
    {
        var sounding = new double[beats.Count][];
        var struck = new double[beats.Count];
        for (var beat = 0; beat < beats.Count; beat++)
        {
            sounding[beat] = new double[12];
        }

        var at = 0;
        foreach (var note in notes)
        {
            while (at + 1 < beats.Count && beats[at + 1] <= note.Start)
            {
                at++;
            }
            for (var beat = at; beat + 1 < beats.Count && beats[beat] < note.End; beat++)
            {
                sounding[beat][note.PitchClass] += note.Loudness * note.Within(beats[beat], beats[beat + 1]);
            }

            var nearest = at + 1 < beats.Count && beats[at + 1] - note.Start < note.Start - beats[at] ? at + 1 : at;
            if (note.Pitch < 48 && Math.Abs(beats[nearest] - note.Start) < 0.09)
            {
                struck[nearest] += note.Loudness;
            }
        }

        var usual = struck.Where(loudness => loudness > 0).DefaultIfEmpty(1).Average();
        var changes = new double[beats.Count];
        for (var beat = 1; beat < beats.Count; beat++)
        {
            changes[beat] = Unlike(sounding[beat - 1], sounding[beat]) + (0.3 * Math.Min(2, struck[beat] / usual));
        }
        return changes;
    }

    private static double Unlike(double[] a, double[] b)
    {
        var (dot, first, second) = (0.0, 0.0, 0.0);
        for (var i = 0; i < 12; i++)
        {
            dot += a[i] * b[i];
            first += a[i] * a[i];
            second += b[i] * b[i];
        }
        return first == 0 || second == 0 ? 0 : 1 - (dot / Math.Sqrt(first * second));
    }

    private static (int BeatsInBar, int First) BestBar(double[] changes)
    {
        var best = (BeatsInBar: 4, First: 0);
        var most = double.NegativeInfinity;
        foreach (var beatsInBar in new[] { 4, 3 })
        {
            for (var first = 0; first < beatsInBar; first++)
            {
                var on = changes.Where((_, beat) => beat % beatsInBar == first).Average();
                var off = changes.Where((_, beat) => beat % beatsInBar != first).Average();
                var score = (on - off) * (beatsInBar == 4 ? 1.1 : 1); // most songs are in four
                if (score > most + 1e-9)
                {
                    (most, best) = (score, (beatsInBar, first));
                }
            }
        }
        return best;
    }

    // Whether the harmony turns at one bar and hardly at the next, all through.
    private static bool EveryOtherBarHolds(double[] changes, int first)
    {
        double Turning(int offset) => changes.Where((_, beat) => beat % 8 == (first + offset) % 8).Average();
        var (even, odd) = (Turning(0), Turning(4));
        var (more, less) = (Math.Max(even, odd), Math.Min(even, odd));
        return less < more * 0.45;
    }

    private static BeatGrid WholeBars(List<double> beats, int beatsInBar, int first, double firstSound, double lastSound)
    {
        var from = first;
        while (from + beatsInBar < beats.Count && beats[from + beatsInBar] <= firstSound + 0.07)
        {
            from += beatsInBar;
        }

        var kept = new List<double>();
        for (var beat = from; beat < beats.Count; beat++)
        {
            kept.Add(beats[beat]);
            if ((beat - from) % beatsInBar == 0 && beat > from && beats[beat] > lastSound - 0.07)
            {
                break;
            }
        }
        while ((kept.Count - 1) % beatsInBar != 0)
        {
            kept.Add((2 * kept[^1]) - kept[^2]);
        }
        return new BeatGrid(kept, beatsInBar);
    }
}
