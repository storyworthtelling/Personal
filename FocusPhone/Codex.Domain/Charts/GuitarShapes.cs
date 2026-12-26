namespace Codex.Domain.Charts;

/// <summary>Where the fingers go: a fret for each string from the lowest, 0 for open, <see cref="Muted"/> for not played.</summary>
public sealed record GuitarShape(IReadOnlyList<int> Frets)
{
    public const int Muted = -1;

    /// <summary>The strings' own notes, low E to high E.</summary>
    public static IReadOnlyList<int> Strings { get; } = [40, 45, 50, 55, 59, 64];

    /// <summary>What sounds, lowest string first.</summary>
    public IReadOnlyList<int> Pitches =>
        [.. Frets.Select((fret, at) => (fret, at)).Where(held => held.fret != Muted).Select(held => Strings[held.at] + held.fret)];

    private IEnumerable<int> Pressed => Frets.Where(fret => fret > 0);

    /// <summary>One finger laid across: no open string, and the lowest fret held on more than one string.</summary>
    public bool Barred => !Frets.Contains(0) && Pressed.Any() && Pressed.Count(fret => fret == Pressed.Min()) > 1;

    public int Fingers => Barred ? 1 + Pressed.Count(fret => fret > Pressed.Min()) : Pressed.Count();

    /// <summary>The frets the hand spans.</summary>
    public int Reach => Pressed.Any() ? Pressed.Max() - Pressed.Min() + 1 : 0;

    /// <summary>The fret at the top of its diagram: the nut's, unless the shape is too far up to show from there.</summary>
    public int TopFret => Pressed.Any() && Pressed.Max() > 4 ? Pressed.Min() : 1;

    /// <summary>How hard it is to hold, for choosing a capo: fingers, a barre well above them, and strings muted in the middle.</summary>
    public double Effort
    {
        get
        {
            var first = Enumerable.Range(0, Frets.Count).First(at => Frets[at] != Muted);
            var inside = Frets.Skip(first).Count(fret => fret == Muted);
            return Fingers + (Barred ? 4 : 0) + (Math.Max(0, Reach - 3) * 1.5) + inside;
        }
    }

    internal static GuitarShape Read(string frets) => new([.. frets.Select(fret => fret == 'x' ? Muted : fret - '0')]);
}

/// <summary>
/// How a shape is drawn, on the phone and on paper alike: strings across, frets down, and room above for the rings and
/// crosses of the strings that aren't held.
/// </summary>
public static class FretDiagram
{
    public const float Width = 74;
    public const float Height = 84;
    public const int Frets = 4;
    public const float Left = 13;
    public const float Top = 20;
    public const float Across = 10.8f;
    public const float Down = 15;
    public const float RingY = 11;
    public const float Ring = 3;
    public const float Dot = 4.8f;

    public static float DotY(GuitarShape shape, int fret) => Top + ((fret - shape.TopFret + 0.5f) * Down);
}

/// <summary>
/// The shapes a guitarist would reach for: the open ones everybody learns, else a barre moved up the neck, and for a chord
/// over another bass the usual slash shape, else the easiest that has its notes.
/// </summary>
public static class GuitarShapes
{
    private static readonly Dictionary<Chord, GuitarShape> Open = new (string Name, int Root, ChordKind Kind, int? Bass, string Frets)[]
    {
        ("C", 0, ChordKind.Major, null, "x32010"), ("D", 2, ChordKind.Major, null, "xx0232"), ("E", 4, ChordKind.Major, null, "022100"),
        ("G", 7, ChordKind.Major, null, "320003"), ("A", 9, ChordKind.Major, null, "x02220"),
        ("Am", 9, ChordKind.Minor, null, "x02210"), ("Dm", 2, ChordKind.Minor, null, "xx0231"), ("Em", 4, ChordKind.Minor, null, "022000"),
        ("C7", 0, ChordKind.Dominant7, null, "x32310"), ("D7", 2, ChordKind.Dominant7, null, "xx0212"), ("E7", 4, ChordKind.Dominant7, null, "020100"),
        ("G7", 7, ChordKind.Dominant7, null, "320001"), ("A7", 9, ChordKind.Dominant7, null, "x02020"), ("B7", 11, ChordKind.Dominant7, null, "x21202"),
        ("Cmaj7", 0, ChordKind.Major7, null, "x32000"), ("Dmaj7", 2, ChordKind.Major7, null, "xx0222"), ("Emaj7", 4, ChordKind.Major7, null, "021100"),
        ("Fmaj7", 5, ChordKind.Major7, null, "xx3210"), ("Gmaj7", 7, ChordKind.Major7, null, "320002"), ("Amaj7", 9, ChordKind.Major7, null, "x02120"),
        ("Am7", 9, ChordKind.Minor7, null, "x02010"), ("Dm7", 2, ChordKind.Minor7, null, "xx0211"), ("Em7", 4, ChordKind.Minor7, null, "022030"),
        ("Bm7", 11, ChordKind.Minor7, null, "x20202"),
        ("Dsus4", 2, ChordKind.Suspended4, null, "xx0233"), ("Esus4", 4, ChordKind.Suspended4, null, "022200"),
        ("Gsus4", 7, ChordKind.Suspended4, null, "330013"), ("Asus4", 9, ChordKind.Suspended4, null, "x02230"),
        ("Ddim", 2, ChordKind.Diminished, null, "xx0131"),
        ("C/E", 0, ChordKind.Major, 4, "032010"), ("C/G", 0, ChordKind.Major, 7, "332010"), ("D/F♯", 2, ChordKind.Major, 6, "200232"),
        ("D/A", 2, ChordKind.Major, 9, "x00232"), ("E/G♯", 4, ChordKind.Major, 8, "422100"), ("E/B", 4, ChordKind.Major, 11, "x22100"),
        ("F/A", 5, ChordKind.Major, 9, "x03211"), ("F/C", 5, ChordKind.Major, 0, "x33211"), ("G/B", 7, ChordKind.Major, 11, "x20003"),
        ("G/D", 7, ChordKind.Major, 2, "xx0003"), ("A/C♯", 9, ChordKind.Major, 1, "x42220"), ("A/E", 9, ChordKind.Major, 4, "002220"),
        ("Am/G", 9, ChordKind.Minor, 7, "302210"), ("Am/C", 9, ChordKind.Minor, 0, "x32210"), ("Am/E", 9, ChordKind.Minor, 4, "002210"),
        ("Em/G", 4, ChordKind.Minor, 7, "322000"), ("Em/B", 4, ChordKind.Minor, 11, "x22000"),
        ("Dm/F", 2, ChordKind.Minor, 5, "xx3231"), ("Dm/A", 2, ChordKind.Minor, 9, "x00231"),
    }.ToDictionary(shape => new Chord(shape.Root, shape.Kind, shape.Bass), shape => GuitarShape.Read(shape.Frets));

    // Barre shapes by how far each string is above the barre, with the root on the low E and on the A.
    private static readonly Dictionary<ChordKind, string> OnTheE = new()
    {
        [ChordKind.Major] = "022100", [ChordKind.Minor] = "022000", [ChordKind.Dominant7] = "020100", [ChordKind.Major7] = "021100",
        [ChordKind.Minor7] = "020000", [ChordKind.Suspended4] = "022200",
    };

    private static readonly Dictionary<ChordKind, string> OnTheA = new()
    {
        [ChordKind.Major] = "x02220", [ChordKind.Minor] = "x02210", [ChordKind.Dominant7] = "x02020", [ChordKind.Major7] = "x02120",
        [ChordKind.Minor7] = "x02010", [ChordKind.Suspended4] = "x02230", [ChordKind.Diminished] = "x0121x",
    };

    private const int HighestFret = 12;
    private const int WidestReach = 4;

    public static GuitarShape For(Chord chord)
    {
        var plain = chord.Bass == chord.Root ? chord with { Bass = null } : chord;
        if (Open.TryGetValue(plain, out var open))
        {
            return open;
        }

        if (plain.Bass is not null)
        {
            return Search(plain) ?? For(plain with { Bass = null });
        }

        var moved = new List<GuitarShape>();
        if (OnTheE.TryGetValue(plain.Kind, out var e))
        {
            moved.Add(Up(e, Spelling.Wrap(plain.Root - 4, 12)));
        }
        moved.Add(Up(OnTheA[plain.Kind], Spelling.Wrap(plain.Root - 9, 12)));
        return moved.MinBy(shape => shape.Frets.Max())!;
    }

    private static GuitarShape Up(string shape, int by) =>
        new([.. GuitarShape.Read(shape).Frets.Select(fret => fret == GuitarShape.Muted ? fret : fret + by)]);

    // Every way to have the bass at the bottom and the rest of the chord above it within one hand's reach.
    private static GuitarShape? Search(Chord chord)
    {
        GuitarShape? best = null;
        var needed = chord.Steps.Where(step => chord.Steps.Count == 3 || step != 7)
            .Select(step => Spelling.Wrap(chord.Root + step, 12)).Append(chord.Lowest).ToHashSet();
        for (var low = 1; low + WidestReach - 1 <= HighestFret; low++)
        {
            for (var at = 0; at < 3; at++)
            {
                foreach (var bass in Places(at, low, note => note == chord.Lowest))
                {
                    var frets = Enumerable.Repeat(GuitarShape.Muted, GuitarShape.Strings.Count).ToArray();
                    frets[at] = bass;
                    Fill(at + 1, low, frets);
                }
            }
        }
        return best;

        IEnumerable<int> Places(int at, int low, Func<int, bool> wanted) =>
            Enumerable.Range(low, WidestReach).Append(0).Where(fret => wanted((GuitarShape.Strings[at] + fret) % 12));

        void Fill(int at, int low, int[] frets)
        {
            if (at == frets.Length)
            {
                var shape = new GuitarShape([.. frets]);
                if (shape.Fingers <= 4 && shape.Pitches.Count >= 4
                    && needed.IsSubsetOf(shape.Pitches.Select(pitch => pitch % 12))
                    && (best is null || Cost(shape) < Cost(best)))
                {
                    best = shape;
                }
                return;
            }

            foreach (var fret in Places(at, low, chord.Holds).Append(GuitarShape.Muted))
            {
                frets[at] = fret;
                Fill(at + 1, low, frets);
            }
        }

        // Low on the neck, and as full as it can be.
        static double Cost(GuitarShape shape) =>
            shape.Effort + (0.3 * shape.Frets.Max()) - (0.5 * shape.Pitches.Count);
    }
}

/// <summary>
/// Where to put the capo. Each fret turns the song into another key's shapes; the easiest is the one whose shapes, each
/// counted as often as the song plays it, are least work to hold.
/// </summary>
public static class Capo
{
    public const int Highest = 9;

    // Past the seventh fret a guitar has little neck left, so Score doesn't suggest it.
    private const int HighestSuggested = 7;
    private const double EachFret = 0.12;

    public static int Easiest(IReadOnlyList<PlacedChord> chords)
    {
        var played = chords.GroupBy(chord => chord.Chord).Select(same => (Chord: same.Key, Beats: same.Sum(chord => chord.Beats))).ToList();
        var beats = Math.Max(1, played.Sum(chord => chord.Beats));
        return Enumerable.Range(0, HighestSuggested + 1).MinBy(fret =>
            (EachFret * fret) + (played.Sum(chord => chord.Beats * GuitarShapes.For(chord.Chord.Moved(-fret)).Effort) / beats));
    }
}
