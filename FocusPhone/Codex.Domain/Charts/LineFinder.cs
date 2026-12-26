namespace Codex.Domain.Charts;

/// <summary>A note of a written part. Steps are sixteenths (quarters of a beat) from the start of the song.</summary>
public readonly record struct LineNote(int Step, int Steps, int Pitch)
{
    public const int StepsInABeat = 4;

    public int End => Step + Steps;
}

/// <summary>Picks the single lines out of everything heard, the tune and the bass, and sets them on the beat to be written down.</summary>
public static class LineFinder
{
    private const int TuneFrom = 55;
    private const int TuneTo = 96;
    private const int BassTo = 55;
    private const double WorthPlaying = -0.05;
    private const double BassLoudness = 0.9; // of the usual low note; fainter ones are mostly the room
    private const int BassReach = 8; // semitones above where this song's bass sits
    private const double MostForHeight = 0.35;
    private const double PerSemitoneUp = 0.045;
    private const double PerSemitoneLeapt = 0.02;
    private const double StruckAgain = 0.85; // of how hard the note before it was struck

    /// <summary>
    /// The tune: the run of notes that stands out most, louder and higher than what surrounds it, and moves the least. A
    /// note the accompaniment plays while the tune rests is worth nothing, so the rest stays a rest.
    /// </summary>
    public static IReadOnlyList<LineNote> Melody(IReadOnlyList<HeardNote> notes, BeatGrid grid)
    {
        var heard = notes.Where(note => note.Pitch is >= TuneFrom and <= TuneTo).ToList();
        if (heard.Count == 0)
        {
            return [];
        }

        var usual = heard.Select(note => note.Loudness).Order().ElementAt(heard.Count / 2);
        var middle = heard.Sum(note => note.Pitch * note.Loudness) / heard.Sum(note => note.Loudness);
        var placed = heard.Select(note => (Line: Placed(note, grid), Worth:
                (1.2 * (note.Loudness - usual)) + Math.Clamp(PerSemitoneUp * (note.Pitch - middle), -MostForHeight, MostForHeight) - WorthPlaying, note.Loudness))
            .Where(note => note.Line.Step >= 0)
            .OrderBy(note => note.Line.Step).ThenBy(note => note.Line.Pitch)
            .ToList();

        var total = new double[placed.Count];
        var before = new int[placed.Count];
        for (var i = 0; i < placed.Count; i++)
        {
            var (line, worth, _) = placed[i];
            var own = worth * Math.Sqrt(Math.Min(line.Steps, 16));
            var (best, from) = (0.0, -1);
            for (var j = i - 1; j >= 0 && line.Step - placed[j].Line.Step <= 64; j--)
            {
                var earlier = placed[j].Line;
                if (earlier.Step == line.Step)
                {
                    continue;
                }

                // Cutting a held note short for the next loses that much of it.
                var cut = Math.Max(0, earlier.End - line.Step) / (double)earlier.Steps;
                var score = total[j] - (PerSemitoneLeapt * Math.Abs(earlier.Pitch - line.Pitch))
                    - (cut * Math.Max(0, placed[j].Worth) * Math.Sqrt(Math.Min(earlier.Steps, 16)));
                if (score > best)
                {
                    (best, from) = (score, j);
                }
            }
            total[i] = own + best;
            before[i] = from;
        }

        if (total.Length == 0 || total.Max() <= 0)
        {
            return [];
        }

        var run = new List<(LineNote Line, double Loudness)>();
        for (var i = Array.IndexOf(total, total.Max()); i >= 0; i = before[i])
        {
            run.Add((placed[i].Line, placed[i].Loudness));
        }
        run.Reverse();
        return OneAtATime(Struck(run));
    }

    /// <summary>
    /// A held note is often heard as struck again while it rings. The same note straight after itself is that, unless it
    /// falls on an eighth and is struck about as hard.
    /// </summary>
    private static List<LineNote> Struck(List<(LineNote Line, double Loudness)> run)
    {
        var struck = new List<LineNote>();
        var last = 0.0;
        foreach (var (line, loudness) in run)
        {
            if (struck.Count > 0 && struck[^1].Pitch == line.Pitch && line.Step - struck[^1].End <= 1 && (line.Step % 2 != 0 || loudness < StruckAgain * last))
            {
                struck[^1] = struck[^1] with { Steps = line.End - struck[^1].Step };
                continue;
            }
            struck.Add(line);
            last = loudness;
        }
        return struck;
    }

    /// <summary>The bass: the lowest note struck, until the next. One struck far above a bass still sounding is the chord's.</summary>
    public static IReadOnlyList<LineNote> Bass(IReadOnlyList<HeardNote> notes, BeatGrid grid)
    {
        var low = notes.Where(note => note.Pitch <= BassTo).ToList();
        if (low.Count == 0)
        {
            return [];
        }

        var enough = low.Select(note => note.Loudness).Order().ElementAt(low.Count / 2) * BassLoudness;
        var usual = LowestStruck(low, grid);
        var run = new List<LineNote>();
        foreach (var struck in low.Where(note => note.Loudness >= enough).Select(note => Placed(note, grid)).Where(note => note.Step >= 0)
                     .GroupBy(note => note.Step).OrderBy(group => group.Key))
        {
            var lowest = struck.MinBy(note => note.Pitch);
            if (lowest.Pitch > usual + BassReach || (run.Count > 0 && lowest.Pitch > run[^1].Pitch + 12 && run[^1].End > lowest.Step))
            {
                continue;
            }
            run.Add(lowest);
        }
        return OneAtATime(run);
    }

    // Where this song's bass usually sits: the middle of the lowest notes in each beat.
    private static int LowestStruck(List<HeardNote> low, BeatGrid grid)
    {
        var lowest = low.GroupBy(note => (int)Math.Round(grid.PlaceOf(note.Start))).Select(beat => beat.Min(note => note.Pitch)).Order().ToList();
        return lowest[lowest.Count / 2];
    }

    internal static LineNote Placed(HeardNote note, BeatGrid grid)
    {
        var start = (int)Math.Round(grid.PlaceOf(note.Start) * LineNote.StepsInABeat, MidpointRounding.AwayFromZero);
        var end = grid.PlaceOf(note.End) * LineNote.StepsInABeat;

        // Notes are let go a little early; one that reaches nearly to a beat was meant to.
        var beat = Math.Ceiling(end / LineNote.StepsInABeat) * LineNote.StepsInABeat;
        var written = beat - end <= 1 ? beat : Math.Round(end);
        return new LineNote(start, Math.Max(1, (int)written - start), note.Pitch);
    }

    private static List<LineNote> OneAtATime(List<LineNote> run)
    {
        for (var i = 0; i + 1 < run.Count; i++)
        {
            run[i] = run[i] with { Steps = Math.Min(run[i].Steps, run[i + 1].Step - run[i].Step) };
        }
        return run;
    }
}
