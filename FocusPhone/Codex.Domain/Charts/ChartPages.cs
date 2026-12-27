using Codex.Domain.Music;
using Storyworthtelling.Time;

namespace Codex.Domain.Charts;

/// <summary>What a chart is laid out for.</summary>
public enum ChartPart
{
    Piano,
    Guitar,
    Singing,
    Bass,
    AltoSax,
}

/// <summary>One bar on the page and which of the chart's chords sound in it.</summary>
public sealed record BarCell(int Bar, bool Blank, IReadOnlyList<int> Chords);

/// <summary>A section's bars, four to a line.</summary>
public sealed record BarGrid(int Section, IReadOnlyList<IReadOnlyList<BarCell>> Rows)
{
    public const int BarsInALine = 4;

    public static IReadOnlyList<BarGrid> Of(SongChart chart) =>
    [
        .. chart.Sections.Select((section, at) => new BarGrid(at,
        [
            .. Enumerable.Range(section.Bar, section.Bars).Select(bar => new BarCell(bar, chart.IsBlank(bar), In(chart, bar))).Chunk(BarsInALine),
        ])),
    ];

    private static List<int> In(SongChart chart, int bar) =>
    [
        .. Enumerable.Range(0, chart.Chords.Count).Where(at =>
        {
            var (from, until) = ChartEdits.InTheBar(chart, bar, chart.Chords[at]);
            return from < until;
        }),
    ];
}

/// <summary>The chart page's words and what it lays out (the approved boards 6, 7, 8 and 12).</summary>
public static class ChartPages
{
    /// <summary>How far the key can be moved either way: six half steps reach every key there is.</summary>
    public const int FurthestMove = 6;

    /// <summary>The parts a chart has: singing only for a song somebody sings, a line only where one was heard.</summary>
    public static IReadOnlyList<ChartPart> Parts(SongChart chart) =>
    [
        .. Enum.GetValues<ChartPart>().Where(part => part switch
        {
            ChartPart.Singing => chart.Sections.Any(section => section.Kind != SectionKind.Part),
            ChartPart.Bass => chart.Bass.Count > 0,
            ChartPart.AltoSax => chart.Melody.Count > 0,
            _ => true,
        }),
    ];

    public static string PartName(ChartPart part) => part == ChartPart.AltoSax ? "Alto sax" : part.ToString();

    public const string BassHeading = "The bass line";
    public const string AltoHeading = "The melody, written for alto";
    public const string PianoScore = "Piano score";

    /// <summary>What back is named for from the piano score.</summary>
    public const string TheChart = "The chart";

    /// <summary>"Harbour Light · for two hands".</summary>
    public static string PianoScoreLine(string title) => $"{title} · for two hands";

    /// <summary>A line of the score read aloud: "Bars 3 to 4. Fm7, D♭".</summary>
    public static string Spoken(WrittenScore score, int from, int until)
    {
        var bars = until - from <= 1 ? $"Bar {from + 1}" : $"Bars {from + 1} to {until}";
        var names = score.Bars.Skip(from - score.FirstBar).Take(until - from).SelectMany(bar => bar.Blank ? ["not heard"] : bar.Names.Select(name => name.Name)).ToList();
        return names.Count == 0 ? bars : $"{bars}. {string.Join(", ", names)}";
    }

    /// <summary>"A♭ · 92 beats a minute · 4/4", or "G, moved from A♭ · 92 beats a minute · 4/4". The alto's says the key it
    /// reads and the key the room hears: "F on the page, A♭ in the room · 92 beats a minute".</summary>
    public static string Line(SongChart chart, ChartPart part = ChartPart.Piano) =>
        part == ChartPart.AltoSax && chart.Grid.Steady ? $"{KeyLine(chart, part)} · {Tempo(chart)}"
        : $"{KeyLine(chart, chart.Grid.Steady ? part : ChartPart.Piano)} · {Beat(chart)}";

    /// <summary>"92 beats a minute · 4/4", or that there was no beat to hear.</summary>
    internal static string Beat(SongChart chart) =>
        chart.Grid.Steady ? $"{Tempo(chart)} · {chart.Grid.BeatsInBar}/4" : "no steady beat, so the bars are a guide";

    internal static string Tempo(SongChart chart) => $"{Quantities.Number((long)Math.Round(chart.Grid.BeatsPerMinute))} beats a minute";

    internal static string KeyLine(SongChart chart, ChartPart part) =>
        part == ChartPart.AltoSax ? $"{chart.Key.Moved(Shift(chart, part)).Name} on the page, {chart.PlayedKey.Name} in the room"
        : chart.Moved == 0 ? chart.Key.Name : $"{chart.PlayedKey.Name}, moved from {chart.Key.Name}";

    /// <summary>Every chord the song uses, once, in the order they first come, as it is played now.</summary>
    public static IReadOnlyList<Chord> Used(SongChart chart) =>
        [.. chart.Chords.OrderBy(chord => chord.Beat).Select(chord => chord.Chord.Moved(chart.Moved)).Distinct()];

    /// <summary>A position's notes, bottom to top: "G B♭ E♭".</summary>
    public static string Notes(Chord chord, MusicKey key, IReadOnlyList<int> position) =>
        string.Join(' ', position.Select(pitch => chord.NoteName(key, pitch)));

    /// <summary>The capo in force: the owner's, else the easiest for the key it is played in.</summary>
    public static int CapoOf(SongChart chart) => chart.Capo ?? Easiest(chart);

    private static int Easiest(SongChart chart) =>
        Capo.Easiest([.. chart.Chords.Select(placed => placed with { Chord = placed.Chord.Moved(chart.Moved) })]);

    /// <summary>What a chord on the page is called: the guitar names the shape, not the sound.</summary>
    public static string Name(SongChart chart, ChartPart part, Chord heard)
    {
        var by = Shift(chart, part);
        return heard.Moved(by).Name(chart.Key.Moved(by));
    }

    /// <summary>How far a part's page is from what was heard, in half steps: the moved key, for the
    /// guitar the capo, and for the alto the major sixth it sounds below what it reads.</summary>
    public static int Shift(SongChart chart, ChartPart part) => chart.Moved + part switch
    {
        ChartPart.Guitar => -CapoOf(chart),
        ChartPart.AltoSax => ScoreParts.AltoReadsAbove,
        _ => 0,
    };

    public static string CapoHeading(int capo) => capo == 0 ? "No capo" : $"Capo on fret {capo}";

    /// <summary>"Easiest hands. Sounds in A♭, shapes in G".</summary>
    public static string CapoLine(SongChart chart)
    {
        var (capo, easiest) = (CapoOf(chart), Easiest(chart));
        var keys = capo == 0 ? $"Shapes in {chart.PlayedKey.Name}" : $"Sounds in {chart.PlayedKey.Name}, shapes in {chart.PlayedKey.Moved(-capo).Name}";
        return capo == easiest ? $"Easiest hands. {keys}" : $"{keys}. {(easiest == 0 ? "No capo" : $"Fret {easiest}")} is easiest";
    }

    /// <summary>"One half step down from the recording".</summary>
    public static string MovedLine(int moved)
    {
        var steps = Math.Abs(moved) == 1 ? "One half step" : Quantities.Count(Math.Abs(moved), "half step");
        return moved == 0 ? "The same key as the recording" : $"{steps} {(moved > 0 ? "up" : "down")} from the recording";
    }

    /// <summary>The chart to play along with the recording from, which can't be moved: in its own key, with the capo that
    /// is easiest there.</summary>
    public static SongChart AsRecorded(SongChart chart) => chart.Moved == 0 ? chart : chart with { Moved = 0, Capo = null };

    public const string FollowAlong = "Follow along";
    public const string Now = "Now";
    public const string NowAsRecorded = "Now, in the recording’s key";
    public const string FirstChord = "First chord";
    public const string NoChord = "No chord";

    /// <summary>Over written music that was moved, while the song plays.</summary>
    public const string WrittenAsRecorded = "In the recording’s key while it plays";

    /// <summary>What Score has to say about a chord, on its card.</summary>
    public static string Heard(PlacedChord chord, string name) =>
        chord.Yours ? $"You put in {name}"
        : chord.Sure ? $"Score heard {name}"
        : $"Score heard {name}, and isn’t sure";

    public const string NotHeard = "Something was too loud here for Score to hear it";

    /// <summary>In a bar the room drowned out, on every page.</summary>
    public const string BarNotHeard = "Not heard";

    /// <summary>Under the first bars, while a chord is still in doubt.</summary>
    public const string UnsureHint = "A dotted ring is a chord Score isn’t sure of. Tap it.";

    public const string TapHint = "Tap a chord to change it.";

    /// <summary>What the singing page says when the words don't come with their times.</summary>
    public const string NoTimedWords = "Nobody has timed this song’s words, so here are the chords over the bars.";

    public static string KindName(ChordKind kind) => kind switch
    {
        ChordKind.Minor => "Minor",
        ChordKind.Diminished => "Diminished",
        ChordKind.Dominant7 => "Seventh",
        ChordKind.Major7 => "Major seventh",
        ChordKind.Minor7 => "Minor seventh",
        ChordKind.Suspended4 => "Suspended",
        _ => "Major",
    };

    /// <summary>A shape read aloud, low string to high: "Low E 3, A 2, D open, …".</summary>
    public static string Spoken(GuitarShape shape) => string.Join(", ", shape.Frets.Select((fret, at) =>
        $"{StringNames[at]} {(fret == GuitarShape.Muted ? "not played" : fret == 0 ? "open" : $"fret {fret}")}"));

    private static readonly string[] StringNames = ["Low E", "A", "D", "G", "B", "High E"];
}

/// <summary>Charting a song: the rows that offer it, and what the page says while it is worked out (boards 1 and 4).</summary>
public static class ChartWords
{
    /// <summary>Longer than this holds more sound in memory than a phone should be asked to.</summary>
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(20);

    public const string Make = "Chart this song";
    public const string Open = "Open the chart";
    public const string FromYourFile = "Score reads your own file, with no listening";
    public const string TooLong = "Too long to chart. Score can hold up to 20 minutes";
    public const string Working = "Working out the chart";

    /// <summary>The row on a song's long press, or null when it can't be played. A streamed song says what it asks
    /// of the owner: it has no file to read, so Score hears it through the microphone.</summary>
    /// <param name="busyWith">The song being charted now, if there is one.</param>
    /// <param name="published">Whether its published score is already on the phone (board 14).</param>
    public static (string Words, string? Detail)? Row(Track track, bool charted, string? busyWith, bool published = false)
    {
        if (published)
        {
            return (PublishedWords.OpenScore, null);
        }
        if (charted)
        {
            return (Open, null);
        }
        if (!track.IsPlayable)
        {
            return null;
        }
        if (WorkName.Of(track) is not null)
        {
            return (Make, PublishedWords.RowDetail);
        }
        return (Make, track.Duration > Longest ? TooLong
            : busyWith is not null ? $"Score is still charting {busyWith}"
            : track.Availability == TrackAvailability.Local ? FromYourFile
            : track.Duration > TimeSpan.Zero ? $"Score has to listen all the way through, {Quantities.Clip(track.Duration)}, somewhere quiet"
            : "Score has to listen all the way through, somewhere quiet");
    }

    public static IReadOnlyList<string> Steps { get; } =
        ["Your file, all the way through", "The beat and the bars", "Every note it can hear", "The key and the chords", "The melody and the bass line"];

    /// <summary>What it is doing, by its place in <see cref="Steps"/>.</summary>
    public static string Doing(int step) => step switch
    {
        0 => "Reading your file",
        1 => "Finding the beat",
        2 => "Finding the notes",
        3 => "Finding the chords",
        _ => "Finding the melody",
    };

    /// <summary>"Done", "Now", or null for a step still to come.</summary>
    public static string? State(int step, int now) => step < now ? "Done" : step == now ? "Now" : null;

    public static (string Headline, string Detail) Ready(string title) => ($"The chart for {title} is ready.", "It’s kept, and opens from the song’s long press too.");

    public const string NothingHeard = "Score couldn’t hear any notes in this one.";

    /// <summary>The log's line: counts only, never the song.</summary>
    public static string Log(SongChart chart, TimeSpan sound, TimeSpan took, bool timedWords) =>
        $"CHART made in {took.TotalSeconds:0} s from {sound.TotalSeconds:0} s of sound: {chart.Grid.Bars} bars of {chart.Grid.BeatsInBar}, "
        + $"{chart.Chords.Count} chords, {chart.Chords.Count(chord => !chord.Sure)} unsure, {chart.Sections.Count} sections"
        + $"{(chart.Grid.Steady ? string.Empty : ", no steady beat")}{(timedWords ? ", timed words" : string.Empty)}";
}

/// <summary>How loud the song is through its length, drawn while it is worked on.</summary>
public static class Loudness
{
    public const int Strokes = 57;

    /// <summary>A stroke's height for each stretch of the song, from 0 to 1 against its loudest.</summary>
    public static IReadOnlyList<float> Of(ReadOnlySpan<float> sound, int strokes = Strokes)
    {
        var heights = new float[strokes];
        for (var at = 0; at < strokes; at++)
        {
            var (from, until) = ((int)((long)sound.Length * at / strokes), (int)((long)sound.Length * (at + 1) / strokes));
            var sum = 0.0;
            for (var i = from; i < until; i++)
            {
                sum += sound[i] * sound[i];
            }
            heights[at] = until > from ? (float)Math.Sqrt(sum / (until - from)) : 0;
        }

        var loudest = heights.Max();
        return loudest <= 0 ? heights : [.. heights.Select(height => height / loudest)];
    }
}
