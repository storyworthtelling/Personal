using System.Text.Json;
using System.Text.Json.Serialization;
using Codex.Domain.Charts;

namespace Codex.Infrastructure.Music;

/// <summary>
/// A chart as text, for the phone's database and the Drive copy. The long lists are runs of whole numbers (times in
/// milliseconds, loudness in hundredths), so a song is some tens of kilobytes.
/// </summary>
public static class SongChartCodec
{
    private const int Format = 1;

    private static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static string Write(SongChart chart) => JsonSerializer.Serialize(new Kept
    {
        Format = Format,
        Maker = chart.Version,
        Key = [chart.Key.Tonic, chart.Key.Minor ? 1 : 0],
        BeatsInBar = chart.Grid.BeatsInBar,
        Loose = chart.Grid.Steady ? null : true,
        Beats = [.. chart.Grid.Beats.Select(Thousandths)],
        Chords = [.. chart.Chords.Select(chord => new KeptChord
        {
            At = [chord.Beat, chord.Beats],
            Chord = Numbers(chord.Chord),
            Unsure = chord.Sure ? null : true,
            Others = [.. chord.Others.Select(Numbers)],
            Yours = chord.Yours ? true : null,
            WordsLater = chord.WordsLater == 0 ? null : chord.WordsLater,
        })],
        Melody = [.. chart.Melody.SelectMany(Numbers)],
        Bass = [.. chart.Bass.SelectMany(Numbers)],
        Sections = [.. chart.Sections.Select(section => new KeptSection { At = [section.Bar, section.Bars], Kind = section.Kind.ToString(), Name = section.Name })],
        Notes = [.. chart.Notes.SelectMany(note => new[]
        {
            Thousandths(note.Start), Thousandths(note.End), note.Pitch, (int)Math.Round(note.Loudness * 100),
        })],
        Blank = chart.BlankBars.Count == 0 ? null : [.. chart.BlankBars],
        Moved = chart.Moved == 0 ? null : chart.Moved,
        Capo = chart.Capo,
        Piece = chart.Piece?.ToString(),
    }, Options);

    /// <summary>The chart, or null when the text isn't one this build reads.</summary>
    public static SongChart? Read(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<Kept>(text, Options) is { Format: Format, Beats.Length: > 1, BeatsInBar: > 0, Key.Length: 2 } kept ? Chart(kept) : null;
        }
        catch (Exception e) when (e is JsonException or IndexOutOfRangeException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    /// <summary>Whether the owner has put a chord right in it, told from the text alone.</summary>
    public static bool IsCorrected(string text) =>
        text.Contains("\"yours\":true", StringComparison.Ordinal) || text.Contains("\"wordsLater\":", StringComparison.Ordinal);

    private static SongChart Chart(Kept kept) => new(
        kept.Maker,
        new MusicKey(kept.Key[0], kept.Key[1] == 1),
        new BeatGrid([.. kept.Beats.Select(Seconds)], kept.BeatsInBar, kept.Loose is null),
        [.. kept.Chords.Select(chord => new PlacedChord(chord.At[0], chord.At[1], ChordOf(chord.Chord), chord.Unsure is null, [.. chord.Others.Select(ChordOf)], chord.Yours is true, chord.WordsLater ?? 0))],
        [.. kept.Melody.Chunk(3).Select(LineNoteOf)],
        [.. kept.Bass.Chunk(3).Select(LineNoteOf)],
        [.. kept.Sections.Select(section => new ChartSection(section.At[0], section.At[1], Enum.Parse<SectionKind>(section.Kind), section.Name))],
        [.. kept.Notes.Chunk(4).Select(note => new HeardNote(Seconds(note[0]), Seconds(note[1]), note[2], note[3] / 100.0))],
        kept.Blank ?? [],
        kept.Moved ?? 0,
        kept.Capo,
        Enum.TryParse<PieceKind>(kept.Piece, out var piece) ? piece : null);

    private static int Thousandths(double seconds) => (int)Math.Round(seconds * 1000);

    private static double Seconds(int thousandths) => thousandths / 1000.0;

    private static int[] Numbers(LineNote note) => [note.Step, note.Steps, note.Pitch];

    private static LineNote LineNoteOf(int[] note) => new(note[0], note[1], note[2]);

    private static string Numbers(Chord chord) => chord.Bass is { } bass ? $"{chord.Root} {chord.Kind} {bass}" : $"{chord.Root} {chord.Kind}";

    private static Chord ChordOf(string text)
    {
        var parts = text.Split(' ');
        return new Chord(int.Parse(parts[0]), Enum.Parse<ChordKind>(parts[1]), parts.Length > 2 ? int.Parse(parts[2]) : null);
    }

    private sealed class Kept
    {
        [JsonPropertyName("v")] public int Format { get; init; }
        [JsonPropertyName("maker")] public int Maker { get; init; }
        [JsonPropertyName("key")] public int[] Key { get; init; } = [];
        [JsonPropertyName("beatsInBar")] public int BeatsInBar { get; init; }
        [JsonPropertyName("loose")] public bool? Loose { get; init; }
        [JsonPropertyName("beats")] public int[] Beats { get; init; } = [];
        [JsonPropertyName("chords")] public KeptChord[] Chords { get; init; } = [];
        [JsonPropertyName("melody")] public int[] Melody { get; init; } = [];
        [JsonPropertyName("bass")] public int[] Bass { get; init; } = [];
        [JsonPropertyName("sections")] public KeptSection[] Sections { get; init; } = [];
        [JsonPropertyName("notes")] public int[] Notes { get; init; } = [];
        [JsonPropertyName("blank")] public int[]? Blank { get; init; }
        [JsonPropertyName("moved")] public int? Moved { get; init; }
        [JsonPropertyName("capo")] public int? Capo { get; init; }
        [JsonPropertyName("piece")] public string? Piece { get; init; }
    }

    private sealed class KeptChord
    {
        [JsonPropertyName("at")] public int[] At { get; init; } = [];
        [JsonPropertyName("chord")] public string Chord { get; init; } = string.Empty;
        [JsonPropertyName("unsure")] public bool? Unsure { get; init; }
        [JsonPropertyName("others")] public string[] Others { get; init; } = [];
        [JsonPropertyName("yours")] public bool? Yours { get; init; }
        [JsonPropertyName("wordsLater")] public int? WordsLater { get; init; }
    }

    private sealed class KeptSection
    {
        [JsonPropertyName("at")] public int[] At { get; init; } = [];
        [JsonPropertyName("kind")] public string Kind { get; init; } = string.Empty;
        [JsonPropertyName("name")] public string Name { get; init; } = string.Empty;
    }
}
