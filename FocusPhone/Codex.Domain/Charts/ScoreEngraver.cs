namespace Codex.Domain.Charts;

/// <summary>What a piece of lettering on a score is, which is how big it is set.</summary>
public enum ScoreLettering
{
    ChordName,
    Word,
    BarNumber,
    NotHeard,
}

/// <summary>A sign with its origin where it is drawn.</summary>
public readonly record struct DrawnSign(MusicSign Sign, double X, double Y);

/// <summary>A straight line: the staff, a stem, a ledger line or a bar line.</summary>
public readonly record struct DrawnLine(double X1, double Y1, double X2, double Y2, double Thickness);

/// <summary>A beam: its top edge from one stem to the other, and how deep it is.</summary>
public readonly record struct DrawnBeam(double X1, double Y1, double X2, double Y2, double Depth);

/// <summary>A tie from one head to the next, bowed up or down.</summary>
public readonly record struct DrawnTie(double X1, double X2, double Y, bool Up)
{
    private const double Depth = 0.22;

    /// <summary>How high the control points of its outer and inner curves are, a quarter in from each end.</summary>
    public (double Outer, double Inner) Bow
    {
        get
        {
            var height = Math.Clamp((X2 - X1) * 0.18, 0.5, 1.3);
            return Up ? (Y - height, Y - height + Depth) : (Y + height, Y + height - Depth);
        }
    }
}

/// <summary>Lettering, from its left end on its baseline.</summary>
public readonly record struct DrawnWord(string Text, double X, double Y, ScoreLettering Kind);

/// <summary>Where a bar is, for the band that follows the song.</summary>
public readonly record struct DrawnBar(int Bar, double Left, double Right);

/// <summary>
/// One line of a score, placed. Every measure is in spaces between two lines of the staff, from the line's top left corner.
/// </summary>
/// <param name="Scale">Less than one for a bar too full for the width, which is drawn smaller to fit.</param>
/// <param name="StavesFrom">The top line of the first staff.</param>
/// <param name="StavesUntil">The bottom line of the last.</param>
public sealed record ScoreSystem(
    int From,
    int Until,
    double Width,
    double Height,
    double Scale,
    IReadOnlyList<DrawnSign> Signs,
    IReadOnlyList<DrawnLine> Lines,
    IReadOnlyList<DrawnBeam> Beams,
    IReadOnlyList<DrawnTie> Ties,
    IReadOnlyList<DrawnWord> Words,
    IReadOnlyList<DrawnBar> Bars,
    double StavesFrom,
    double StavesUntil)
{
    private const double BandOver = 2.2;

    /// <summary>The band behind one of its bars as the song reaches it, at the size the line is drawn, or null for a bar on
    /// another line.</summary>
    public (double Left, double Top, double Right, double Bottom)? BandOf(int bar) =>
        bar < From || bar >= Until ? null
        : (Bars[bar - From].Left * Scale, Math.Max(0, StavesFrom - BandOver) * Scale, Bars[bar - From].Right * Scale, Math.Min(Height, StavesUntil + BandOver) * Scale);
}

/// <summary>
/// Sets a written score in lines of a given width: spaces the notes by how long they last, keeps every head, accidental,
/// word and chord name clear of its neighbour, and draws stems, beams, ties, rests and ledger lines.
/// </summary>
public static class ScoreEngraver
{
    /// <summary>How tall each kind of lettering is set, in spaces.</summary>
    public static double Size(ScoreLettering kind) => kind switch
    {
        ScoreLettering.ChordName => 2.1,
        ScoreLettering.BarNumber => 1.4,
        _ => 2.0,
    };

    private const double StaffLine = 0.1;
    private const double Stem = 0.12;
    private const double Ledger = 0.16;
    private const double ShortestTie = 1.4;
    private const double BarLine = 0.16;
    private const double LastBarLine = 0.5;
    private const double BeamDepth = 0.5;
    private const double BeamApart = 0.75;
    private const double StemLength = 3.5;
    private const double ShortestStem = 2.6;
    private const double LedgerOut = 0.35;
    private const double HeadWidth = 1.18;
    private const double Clear = 0.35;
    private const double WordsApart = 0.7;
    private const double WordOffLine = 0.35;
    private const double NamesApart = 0.6;
    private const double Tightest = 0.5;
    private const double Loosest = 1.7;
    private const double Comfortable = 0.72;

    /// <param name="width">How wide a line may be, in spaces.</param>
    /// <param name="measure">How wide some lettering is, in spaces, at its <see cref="Size"/>.</param>
    public static IReadOnlyList<ScoreSystem> Engrave(WrittenScore score, double width, Func<string, ScoreLettering, double> measure)
    {
        var bars = score.Bars.Select(bar => Columns(bar, score, measure)).ToList();
        var systems = new List<ScoreSystem>();
        for (var from = 0; from < bars.Count;)
        {
            var until = from + 1;
            while (until < bars.Count && Spaced(score, bars, from, until + 1, Comfortable).Width <= width)
            {
                until++;
            }

            var last = until == bars.Count;
            var least = Spaced(score, bars, from, until, Tightest);
            var scale = Math.Min(1, width / least.Width);
            systems.Add(new Drawing(score, scale < 1 ? least : Stretched(score, bars, from, until, width, last), scale, measure).Draw());
            from = until;
        }
        return systems;
    }

    // ---- Across the page ----

    /// <summary>One moment of a bar and the room it needs either side.</summary>
    private sealed record Column(int Step, double Left, double Right, double Ideal, string? Name, double NameWidth, WrittenSyllable? Word, double WordWidth);

    private sealed record Spacing(int From, double Lead, IReadOnlyList<(double Left, double Right, IReadOnlyDictionary<int, double> At)> Bars, double Width);

    private static List<Column> Columns(WrittenBar bar, WrittenScore score, Func<string, ScoreLettering, double> measure)
    {
        var chords = bar.Staves.SelectMany((staff, at) => staff.SelectMany((voice, v) => voice.Where(chord => v == 0 || !chord.IsRest).Select(chord => (Staff: at, Voice: v, Chord: chord)))).ToLookup(chord => chord.Chord.Step);
        var steps = chords.Select(at => at.Key).Concat(bar.Names.Select(name => name.Step)).Concat(bar.Words.Select(word => word.Step)).Append(0).Distinct().Order().ToList();
        var length = score.BeatsInBar * LineNote.StepsInABeat;
        return
        [
            .. steps.Select((step, at) =>
            {
                var here = chords[step].Select(chord => Room(chord.Chord, bar.Staves[chord.Staff], chord.Voice, score.Staves[chord.Staff])).ToList();
                var lasts = (at + 1 < steps.Count ? steps[at + 1] : length) - step;
                var name = bar.Names.Where(name => name.Step == step).Select(name => name.Name).FirstOrDefault();
                var word = bar.Words.Where(word => word.Step == step).Select(word => (WrittenSyllable?)word).FirstOrDefault();
                return new Column(step, here.Select(room => room.Left).DefaultIfEmpty(0).Max(), here.Select(room => room.Right).DefaultIfEmpty(0.6).Max(),
                    2.2 * Math.Sqrt(lasts / 2.0), name, name is null ? 0 : measure(name, ScoreLettering.ChordName),
                    word, word is { } sung ? measure(sung.Text, ScoreLettering.Word) : 0);
            }),
        ];
    }

    private static (double Left, double Right) Room(WrittenChord chord, IReadOnlyList<IReadOnlyList<WrittenChord>> staff, int voice, Clef clef)
    {
        if (chord.IsRest)
        {
            return (0, MusicGlyphs.Of(RestSign(chord.Steps)).Right);
        }

        var up = StemsUp(chord, staff.Count > 1 ? voice : null, clef);
        var shape = Heads(chord, up, Shift(chord, staff, voice));
        var left = shape.Accidentals.Select(mark => -mark.X).Append(-shape.Heads.Min(head => head.X)).Max();
        var right = shape.Heads.Max(head => head.X) + HeadWidth + (chord.Dotted ? 0.8 : 0) + (up && Flagged(chord, staff[voice]) ? 0.8 : 0);
        return (left, right);
    }

    // Whether a short note has a flag of its own, which reaches past its head, rather than a beam to a neighbour in its beat.
    private static bool Flagged(WrittenChord chord, IReadOnlyList<WrittenChord> voice) => chord.Beams > 0 && !voice.Any(other =>
        !other.IsRest && other.Beams > 0 && other.Step / LineNote.StepsInABeat == chord.Step / LineNote.StepsInABeat
        && (other.Step + other.Steps == chord.Step || chord.Step + chord.Steps == other.Step));

    /// <summary>Every column's place with the notes as loose as <paramref name="looseness"/> says, and never closer than clear.</summary>
    private static Spacing Spaced(WrittenScore score, List<List<Column>> bars, int from, int until, double looseness)
    {
        var x = Prefix(score, score.FirstBar + from == 0);
        var lead = x;
        var (nameEnds, wordEnds) = (double.MinValue, double.MinValue);
        var placed = new List<(double, double, IReadOnlyDictionary<int, double>)>();
        for (var bar = from; bar < until; bar++)
        {
            var at = new Dictionary<int, double>();
            var left = bar == from ? 0 : x;
            var room = x + (bar == from ? 0.3 : 0.8);
            foreach (var column in bars[bar])
            {
                var here = Math.Max(room + column.Left, nameEnds + NamesApart is var name && column.Name is not null ? name : double.MinValue);
                if (column.Word is not null)
                {
                    here = Math.Max(here, Math.Max(wordEnds + WordsApart, left + WordOffLine) + (column.WordWidth / 2) - (HeadWidth / 2));
                    wordEnds = here + (HeadWidth / 2) + (column.WordWidth / 2);
                }
                if (column.Name is not null)
                {
                    nameEnds = here + column.NameWidth;
                }
                at[column.Step] = here;
                room = Math.Max(here + column.Right + Clear, here + (column.Ideal * looseness));
            }

            x = Math.Max(room, bar + 1 == until ? Math.Max(nameEnds, wordEnds) + Clear : Math.Max(wordEnds + WordOffLine, 0));
            placed.Add((left, x, at));
        }
        return new Spacing(from, lead, placed, x);
    }

    private static Spacing Stretched(WrittenScore score, List<List<Column>> bars, int from, int until, double width, bool last)
    {
        var (low, high) = (Tightest, last ? Loosest : 12.0);
        if (Spaced(score, bars, from, until, high) is { } loose && loose.Width <= width)
        {
            return loose; // a short last line stays short
        }
        for (var i = 0; i < 24; i++)
        {
            var middle = (low + high) / 2;
            (low, high) = Spaced(score, bars, from, until, middle).Width <= width ? (middle, high) : (low, middle);
        }
        return Spaced(score, bars, from, until, low);
    }

    // The clef, the key and, on the first line, the time.
    private static double Prefix(WrittenScore score, bool first) =>
        ClefRoom + (Math.Abs(score.Key.Fifths) * SignatureApart) + (first ? 2.5 : 0.5);

    private const double ClefRoom = 3.5;
    private const double SignatureApart = 0.95;

    // ---- One chord ----

    private static int TopLine(Clef clef) => clef == Clef.Treble ? 38 : 26;

    /// <summary>How far below the staff's top line a place is.</summary>
    private static double YOf(int place, Clef clef) => (TopLine(clef) - place) / 2.0;

    private static MusicSign RestSign(int steps) => steps switch
    {
        1 => MusicSign.Rest16,
        2 or 3 => MusicSign.Rest8,
        4 or 6 => MusicSign.QuarterRest,
        8 => MusicSign.HalfRest,
        _ => MusicSign.WholeRest,
    };

    private static MusicSign HeadSign(int steps) => steps >= 16 ? MusicSign.WholeHead : steps >= 8 ? MusicSign.HalfHead : MusicSign.BlackHead;

    // The upper of two voices has its stems up and the lower down; one alone points toward the middle of the staff.
    private static bool StemsUp(WrittenChord chord, int? voice, Clef clef)
    {
        var middle = TopLine(clef) - 4;
        return voice is { } which ? which == 0
            : chord.Heads.Max(head => head.At.Place) - middle < middle - chord.Heads.Min(head => head.At.Place);
    }

    // The lower voice steps aside where its heads would touch the upper's.
    private static double Shift(WrittenChord chord, IReadOnlyList<IReadOnlyList<WrittenChord>> staff, int voice)
    {
        if (voice == 0 || staff[0].FirstOrDefault(other => other.Step == chord.Step && !other.IsRest) is not { } upper)
        {
            return 0;
        }
        return upper.Heads.Min(head => head.At.Place) - chord.Heads.Max(head => head.At.Place) <= 1 ? HeadWidth + 0.15 : 0;
    }

    private sealed record Placed(IReadOnlyList<(double X, WrittenHead Head)> Heads, IReadOnlyList<(double X, WrittenHead Head)> Accidentals);

    private static Placed Heads(WrittenChord chord, bool up, double shift)
    {
        // Two heads a step apart sit either side of the stem.
        var inOrder = up ? chord.Heads.OrderBy(head => head.At.Place) : chord.Heads.OrderByDescending(head => head.At.Place);
        var heads = new List<(double X, WrittenHead Head)>();
        var (before, aside) = (int.MinValue / 2, false);
        foreach (var head in inOrder)
        {
            aside = Math.Abs(head.At.Place - before) <= 1 && !aside;
            heads.Add((shift + (aside ? up ? HeadWidth - Stem : Stem - HeadWidth : 0), head));
            before = head.At.Place;
        }

        var marks = new List<(double X, WrittenHead Head)>();
        var columns = new List<int>(); // the lowest place each column of accidentals has reached
        var left = heads.Min(head => head.X);
        foreach (var head in chord.Heads.Where(head => head.Accidental is not null).OrderByDescending(head => head.At.Place))
        {
            var column = columns.FindIndex(lowest => lowest - head.At.Place >= 6);
            if (column < 0)
            {
                column = columns.Count;
                columns.Add(0);
            }
            columns[column] = head.At.Place;
            marks.Add((left - 0.25 - MusicGlyphs.Of(head.Accidental!.Value).Right - (column * 1.1), head));
        }
        return new Placed(heads, marks);
    }

    // ---- One line of the score ----

    private sealed class Drawing(WrittenScore score, Spacing spacing, double scale, Func<string, ScoreLettering, double> measure)
    {
        private readonly List<DrawnSign> signs = [];
        private readonly List<DrawnLine> lines = [];
        private readonly List<DrawnBeam> beams = [];
        private readonly List<DrawnTie> ties = [];
        private readonly List<DrawnWord> words = [];
        private double top;
        private double bottom;

        public ScoreSystem Draw()
        {
            var width = spacing.Width;
            var until = spacing.From + spacing.Bars.Count;
            var written = Enumerable.Range(spacing.From, spacing.Bars.Count).Select(bar => score.Bars[bar]).ToList();

            // Each staff is drawn from its own top line, then put under the one above it.
            var y = 0.0;
            var staffTops = new List<double>();
            for (var staff = 0; staff < score.Staves.Count; staff++)
            {
                var from = (Signs: signs.Count, Lines: lines.Count, Beams: beams.Count, Ties: ties.Count, Words: words.Count);
                (top, bottom) = (-0.6, 4.6);
                Staff(staff, written, width);
                double by;
                if (staff == 0)
                {
                    var over = written.Any(bar => bar.Names.Count > 0) ? Size(ScoreLettering.ChordName) + 0.7 : 0;
                    if (score.FirstBar + spacing.From > 0)
                    {
                        top = Math.Min(top, -1.9 - Size(ScoreLettering.BarNumber) + over);
                    }
                    by = over - top;
                    Over(written, by + top - 0.7, by);
                }
                else
                {
                    by = y - top + 1;
                }
                Move(from, by);
                staffTops.Add(by);
                y = by + bottom;
                if (staff == 0 && written.Any(bar => bar.Words.Count > 0))
                {
                    y += Size(ScoreLettering.Word) + 0.3;
                    Under(written, y - 0.4);
                    y += 0.1;
                }
            }

            var (first, last) = (staffTops[0], staffTops[^1] + 4);
            if (score.Staves.Count > 1)
            {
                lines.Add(new DrawnLine(BarLine / 2, first, BarLine / 2, last, BarLine));
            }
            for (var bar = 0; bar < spacing.Bars.Count; bar++)
            {
                var x = spacing.Bars[bar].Right;
                if (spacing.From + bar + 1 == score.Bars.Count)
                {
                    lines.Add(new DrawnLine(x - (LastBarLine / 2), first, x - (LastBarLine / 2), last, LastBarLine));
                    x -= LastBarLine + 0.4;
                }
                lines.Add(new DrawnLine(x - (BarLine / 2), first, x - (BarLine / 2), last, BarLine));
            }

            return new ScoreSystem(score.FirstBar + spacing.From, score.FirstBar + until, width, y + 0.4, scale, signs, lines, beams, ties, words,
                [.. spacing.Bars.Select((bar, at) => new DrawnBar(score.FirstBar + spacing.From + at, bar.Left, bar.Right))], first, last);
        }

        private void Move((int Signs, int Lines, int Beams, int Ties, int Words) from, double by)
        {
            for (var i = from.Signs; i < signs.Count; i++)
            {
                signs[i] = signs[i] with { Y = signs[i].Y + by };
            }
            for (var i = from.Lines; i < lines.Count; i++)
            {
                lines[i] = lines[i] with { Y1 = lines[i].Y1 + by, Y2 = lines[i].Y2 + by };
            }
            for (var i = from.Beams; i < beams.Count; i++)
            {
                beams[i] = beams[i] with { Y1 = beams[i].Y1 + by, Y2 = beams[i].Y2 + by };
            }
            for (var i = from.Ties; i < ties.Count; i++)
            {
                ties[i] = ties[i] with { Y = ties[i].Y + by };
            }
        }

        // The chord names, all on one line, and the number of the bar the line starts at.
        private void Over(List<WrittenBar> written, double baseline, double staff)
        {
            for (var bar = 0; bar < written.Count; bar++)
            {
                foreach (var (step, name) in written[bar].Names)
                {
                    words.Add(new DrawnWord(name, spacing.Bars[bar].At[step], baseline, ScoreLettering.ChordName));
                }
            }
            if (score.FirstBar + spacing.From > 0)
            {
                words.Add(new DrawnWord($"{score.FirstBar + spacing.From + 1}", 0, staff - 1.7, ScoreLettering.BarNumber));
            }
        }

        private void Under(List<WrittenBar> written, double baseline)
        {
            var sung = written.SelectMany((bar, at) => bar.Words.Select(word => (Word: word, X: spacing.Bars[at].At[word.Step] + (HeadWidth / 2)))).ToList();
            for (var at = 0; at < sung.Count; at++)
            {
                var (word, middle) = sung[at];
                var wide = measure(word.Text, ScoreLettering.Word);
                words.Add(new DrawnWord(word.Text, middle - (wide / 2), baseline, ScoreLettering.Word));
                if (word.GoesOn)
                {
                    var from = middle + (wide / 2);
                    var next = at + 1 < sung.Count ? sung[at + 1].X - (measure(sung[at + 1].Word.Text, ScoreLettering.Word) / 2) : from + WordsApart;
                    words.Add(new DrawnWord("-", ((from + next) / 2) - (measure("-", ScoreLettering.Word) / 2), baseline, ScoreLettering.Word));
                }
            }
        }

        private void Staff(int staff, List<WrittenBar> written, double width)
        {
            var clef = score.Staves[staff];
            for (var line = 0; line < 5; line++)
            {
                lines.Add(new DrawnLine(0, line, width, line, StaffLine));
            }

            signs.Add(new DrawnSign(clef == Clef.Treble ? MusicSign.TrebleClef : MusicSign.BassClef, 0.6, clef == Clef.Treble ? 3 : 1));
            if (clef == Clef.Treble)
            {
                (top, bottom) = (-1.5, 5.7);
            }
            Signature(clef);
            if (score.FirstBar + spacing.From == 0)
            {
                Time();
            }

            var voices = written.Max(bar => bar.Staves[staff].Count);
            for (var voice = 0; voice < voices; voice++)
            {
                Voice(staff, voice, written, clef);
            }
        }

        private void Signature(Clef clef)
        {
            // The order the signs are always written in, on the lines and spaces they are always written on.
            int[] sharps = [38, 35, 39, 36, 33, 37, 34];
            int[] flats = [34, 37, 33, 36, 32, 35, 31];
            var fifths = score.Key.Fifths;
            var lower = clef == Clef.Bass ? 14 : 0;
            for (var at = 0; at < Math.Abs(fifths); at++)
            {
                var place = (fifths > 0 ? sharps : flats)[at] - lower;
                signs.Add(new DrawnSign(fifths > 0 ? MusicSign.Sharp : MusicSign.Flat, ClefRoom + (at * SignatureApart), YOf(place, clef)));
            }
        }

        private void Time()
        {
            var x = ClefRoom + (Math.Abs(score.Key.Fifths) * SignatureApart) + 0.4;
            signs.Add(new DrawnSign(MusicGlyphs.Digit(score.BeatsInBar % 10), x, 1));
            signs.Add(new DrawnSign(MusicSign.Digit4, x, 3));
        }

        /// <summary>A chord of the voice with everything about it that is settled before its stem.</summary>
        private sealed record Set(WrittenChord Chord, double X, Placed Placed, bool Up, bool Alone, int Beat)
        {
            public double StemX => X + Placed.Heads[0].X + (Up ? HeadWidth - (Stem / 2) : Stem / 2);
        }

        private void Voice(int staff, int voice, List<WrittenBar> written, Clef clef)
        {
            Set? before = null;
            for (var bar = 0; bar < written.Count; bar++)
            {
                var voices = written[bar].Staves[staff];
                var (left, right, at) = spacing.Bars[bar];
                if (written[bar].Blank)
                {
                    before = null;
                    if (staff == 0 && voice == 0)
                    {
                        var wide = measure(ChartPages.BarNotHeard, ScoreLettering.NotHeard);
                        var from = bar == 0 ? spacing.Lead : left;
                        words.Add(new DrawnWord(ChartPages.BarNotHeard, (from + right - wide) / 2, 2.6, ScoreLettering.NotHeard));
                    }
                    continue;
                }
                if (voice >= voices.Count)
                {
                    before = null;
                    continue;
                }

                var sets = new List<Set>();
                foreach (var chord in voices[voice])
                {
                    if (chord.IsRest)
                    {
                        if (voice == 0)
                        {
                            Rest(chord, chord.Steps == score.BeatsInBar * LineNote.StepsInABeat
                                ? ((bar == 0 ? spacing.Lead : left) + right - MusicGlyphs.Of(MusicSign.WholeRest).Width) / 2
                                : at[chord.Step], voices.Skip(1).SelectMany(lower => lower)
                                    .Any(other => !other.IsRest && other.Step < chord.Step + chord.Steps && other.Step + other.Steps > chord.Step));
                        }
                        continue;
                    }

                    var up = StemsUp(chord, voices.Count > 1 ? voice : null, clef);
                    var set = new Set(chord, at[chord.Step], Heads(chord, up, Shift(chord, voices, voice)), up, voices.Count == 1, chord.Step / LineNote.StepsInABeat);
                    sets.Add(set);
                }

                foreach (var group in Beamed(sets))
                {
                    // The stems of a beam all point the way its furthest note asks.
                    var all = group.Count > 1 && group[0].Alone
                        ? StemsUp(new WrittenChord(0, 4, [.. group.SelectMany(set => set.Chord.Heads)]), null, clef)
                        : group[0].Up;
                    var turned = group.Select(set => set.Up == all ? set : set with { Up = all, Placed = Heads(set.Chord, all, 0) }).ToList();
                    foreach (var set in turned)
                    {
                        Chord(set, clef);
                        if (set.Chord.Continues)
                        {
                            Tie(before, set, spacing.Lead, clef);
                        }
                        before = set.Chord.Held ? set : null;
                    }
                    Stems(turned, clef);
                }
            }

            if (before is not null)
            {
                foreach (var (x, head) in before.Placed.Heads)
                {
                    Tie(before.X + x + HeadWidth, spacing.Width, head, before, clef);
                }
            }
        }

        private void Rest(WrittenChord rest, double x, bool raised)
        {
            var sign = rest.Steps == score.BeatsInBar * LineNote.StepsInABeat ? MusicSign.WholeRest : RestSign(rest.Steps);
            var y = (sign == MusicSign.WholeRest ? 1 : 2) - (raised ? 2 : 0);
            Sign(sign, x, y);
        }

        private void Sign(MusicSign sign, double x, double y)
        {
            signs.Add(new DrawnSign(sign, x, y));
            var glyph = MusicGlyphs.Of(sign);
            Reaches(y + glyph.Top, y + glyph.Bottom);
        }

        private void Reaches(double from, double until) => (top, bottom) = (Math.Min(top, from), Math.Max(bottom, until));

        private void Chord(Set set, Clef clef)
        {
            var sign = HeadSign(set.Chord.Steps);
            var dots = new HashSet<double>();
            var right = set.Placed.Heads.Max(head => head.X) + HeadWidth;
            foreach (var (x, head) in set.Placed.Heads)
            {
                var y = YOf(head.At.Place, clef);
                Sign(sign, set.X + x, y);
                for (var line = -1; line >= y; line--)
                {
                    LedgerLine(set.X + x, line);
                }
                for (var line = 5; line <= y; line++)
                {
                    LedgerLine(set.X + x, line);
                }

                // A dot goes in the space above a note on a line.
                if (set.Chord.Dotted && dots.Add(y == Math.Floor(y) ? y - 0.5 : y))
                {
                    signs.Add(new DrawnSign(MusicSign.Dot, set.X + right + Clear, y == Math.Floor(y) ? y - 0.5 : y));
                }
            }
            foreach (var (x, head) in set.Placed.Accidentals)
            {
                Sign(head.Accidental!.Value, set.X + x, YOf(head.At.Place, clef));
            }

            void LedgerLine(double x, int line)
            {
                var wide = sign == MusicSign.WholeHead ? MusicGlyphs.Of(sign).Width : HeadWidth;
                lines.Add(new DrawnLine(x - LedgerOut, line, x + wide + LedgerOut, line, Ledger));
            }
        }

        private static IEnumerable<List<Set>> Beamed(List<Set> sets)
        {
            for (var at = 0; at < sets.Count;)
            {
                var group = new List<Set> { sets[at++] };
                while (at < sets.Count && group[0].Chord.Beams > 0 && sets[at].Chord.Beams > 0 && sets[at].Beat == group[0].Beat
                    && group[^1].Chord.Step + group[^1].Chord.Steps == sets[at].Chord.Step)
                {
                    group.Add(sets[at++]);
                }
                yield return group;
            }
        }

        private void Stems(List<Set> group, Clef clef)
        {
            if (group[0].Chord.Steps >= 16)
            {
                return;
            }

            var up = group[0].Up;
            var way = up ? -1 : 1;
            var most = group.Max(set => set.Chord.Beams);

            // The head the stem grows past, and the one it starts from.
            double Near(Set set) => YOf(up ? set.Chord.Heads[^1].At.Place : set.Chord.Heads[0].At.Place, clef);
            double Far(Set set) => YOf(up ? set.Chord.Heads[0].At.Place : set.Chord.Heads[^1].At.Place, clef);

            // A stem always reaches the middle line, unless another voice has it.
            double Wanted(Set set)
            {
                var end = Near(set) + (way * StemLength);
                return !set.Alone ? end : up ? Math.Min(end, 2) : Math.Max(end, 2);
            }

            if (group.Count == 1)
            {
                var (set, end) = (group[0], Wanted(group[0]));
                lines.Add(new DrawnLine(set.StemX, Far(set), set.StemX, end, Stem));
                Reaches(end, end);
                if (most > 0)
                {
                    signs.Add(new DrawnSign(most > 1 ? up ? MusicSign.FlagUp16 : MusicSign.FlagDown16 : up ? MusicSign.FlagUp8 : MusicSign.FlagDown8, set.StemX - (Stem / 2), end));
                }
                return;
            }

            // The beam leans the way the notes go, gently, and far enough out that no stem is too short.
            var (first, last) = (group[0], group[^1]);
            var across = last.StemX - first.StemX;
            var lean = Math.Min(1.0, across * 0.2);
            var slope = Math.Clamp(Near(last) - Near(first), -lean, lean) / across;
            var least = ShortestStem + ((most - 1) * BeamApart);
            var start = group.Select(set => (set == first || set == last ? Wanted(set) : Near(set) + (way * least)) - (slope * (set.StemX - first.StemX)))
                .Aggregate((a, b) => up ? Math.Min(a, b) : Math.Max(a, b));
            double Edge(double x) => start + (slope * (x - first.StemX));

            foreach (var set in group)
            {
                lines.Add(new DrawnLine(set.StemX, Far(set), set.StemX, Edge(set.StemX), Stem));
                Reaches(Edge(set.StemX), Edge(set.StemX));
            }
            for (var beam = 0; beam < most; beam++)
            {
                for (var from = 0; from < group.Count; from++)
                {
                    if (group[from].Chord.Beams <= beam)
                    {
                        continue;
                    }

                    var until = from;
                    while (until + 1 < group.Count && group[until + 1].Chord.Beams > beam)
                    {
                        until++;
                    }

                    // One alone gets a stub, toward the note it shares the beat with.
                    var (left, right) = until > from ? (group[from].StemX, group[until].StemX)
                        : from == 0 ? (group[0].StemX, group[0].StemX + 1)
                        : (group[from].StemX - 1, group[from].StemX);
                    var down = (up ? 0 : -BeamDepth) - (way * beam * BeamApart);
                    beams.Add(new DrawnBeam(left - (Stem / 2), Edge(left) + down, right + (Stem / 2), Edge(right) + down, BeamDepth));
                    from = until;
                }
            }
        }

        private void Tie(Set? before, Set set, double lead, Clef clef)
        {
            foreach (var (x, head) in set.Placed.Heads)
            {
                var from = before?.Placed.Heads.Where(other => other.Head.At == head.At).Select(other => before.X + other.X + HeadWidth).FirstOrDefault() ?? lead - 0.6;
                Tie(from == 0 ? lead - 0.6 : from, set.X + x, head, set, clef);
            }
        }

        // Ties bow away from the stem; in a chord, the upper ones up and the lower ones down.
        private void Tie(double from, double until, WrittenHead head, Set set, Clef clef)
        {
            var order = set.Chord.Heads.Select(other => other.At.Place).ToList().IndexOf(head.At.Place);
            var up = !set.Alone ? set.Up : set.Chord.Heads.Count == 1 ? !set.Up : order >= set.Chord.Heads.Count / 2;
            var y = YOf(head.At.Place, clef) + (up ? -0.65 : 0.65);

            // Between heads side by side it reaches over them, or it would be a speck.
            var over = Math.Max(0, (ShortestTie - (until - from - 0.2)) / 2);
            ties.Add(new DrawnTie(from + 0.1 - over, Math.Min(spacing.Width, until - 0.1 + over), y, up));
            Reaches(y - (up ? 1 : 0), y + (up ? 0 : 1));
        }
    }
}
