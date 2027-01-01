using System.Globalization;
using System.Text.Json;
using Codex.Domain.Books;
using Foreword.Domain.Reading;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// The pen notes as they are written in Drive. A year of them is thousands of strokes, all in one file, so a stroke's points
/// are kept as the steps between them, in tenths of a point. The names here are what is on Drive and may not change.
/// </summary>
public static class PenNotesCodec
{
    private const int NewestFormat = 1;
    private const float Step = 0.1f;

    // not copy: the file's own names
    private sealed record File(int V, List<Note> Notes);

    private sealed record Note(string Id, string Date, string Kind, string Source, int Book, int Chapter, int Part, int Verse, int Nth, bool OnText, string Place, List<Stroke> Strokes);

    internal sealed record Stroke(float W, uint C, bool H, string P)
    {
        public static Stroke Of(PenStroke stroke) => new(stroke.Width, stroke.Color, stroke.IsHighlighter, Packed(stroke.Points));

        public PenStroke Open() => new(Unpacked(P), W, C, H);
    }

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static string Write(IEnumerable<PenNote> notes) => JsonSerializer.Serialize(new File(NewestFormat, [.. notes.Select(note => new Note(
        note.Id, note.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), note.Kind.ToString(), note.Source, note.Book, note.Chapter, note.Part,
        note.At.Verse, note.At.Nth, note.OnText, note.Place, [.. note.Strokes.Select(Stroke.Of)]))]), Options);

    /// <summary>Whether the file is from a Foreword newer than this one, which may not be written over.</summary>
    public static bool IsNewer(string json) => IsNewer(json, NewestFormat);

    internal static bool IsNewer(string json, int newest)
    {
        try
        {
            using var file = JsonDocument.Parse(json);
            return file.RootElement.ValueKind == JsonValueKind.Object && file.RootElement.TryGetProperty("v", out var format) && format.GetInt32() > newest;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <exception cref="FormatException">It isn't the notes. It is the only copy, so it is never taken for none.</exception>
    public static IReadOnlyList<PenNote> Read(string json)
    {
        try
        {
            var file = JsonSerializer.Deserialize<File>(json, Options);
            return file is null ? throw new FormatException("The pen notes file is blank.") : [.. file.Notes.Select(note => new PenNote(
                note.Id, DateOnly.ParseExact(note.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture), Enum.Parse<PenKind>(note.Kind), note.Source, note.Book, note.Chapter, note.Part,
                new WordPlace(note.Verse, note.Nth), note.OnText, note.Place, [.. note.Strokes.Select(stroke => stroke.Open())]))];
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or NullReferenceException or IndexOutOfRangeException)
        {
            // Without the message, which could hold a piece of the file.
            throw new FormatException($"The pen notes file couldn’t be read ({ex.GetType().Name}).");
        }
    }

    private static string Packed(IReadOnlyList<PenPoint> points)
    {
        var bytes = new List<byte>();
        var (x, y) = (0, 0);
        foreach (var point in points)
        {
            var (nextX, nextY) = ((int)MathF.Round(point.X / Step), (int)MathF.Round(point.Y / Step));
            Put(nextX - x);
            Put(nextY - y);
            (x, y) = (nextX, nextY);
        }

        return Convert.ToBase64String([.. bytes]);

        void Put(int value)
        {
            var left = (uint)((value << 1) ^ (value >> 31));
            for (; left >= 0x80; left >>= 7)
            {
                bytes.Add((byte)(left | 0x80));
            }

            bytes.Add((byte)left);
        }
    }

    private static List<PenPoint> Unpacked(string packed)
    {
        var bytes = Convert.FromBase64String(packed);
        var points = new List<PenPoint>();
        var (x, y, at) = (0, 0, 0);
        while (at < bytes.Length)
        {
            x += Take();
            y += Take();
            points.Add(new PenPoint(x * Step, y * Step));
        }

        return points;

        int Take()
        {
            uint value = 0;
            var shift = 0;
            byte part;
            do
            {
                part = bytes[at++];
                value |= (uint)(part & 0x7F) << shift;
                shift += 7;
            }
            while ((part & 0x80) != 0);
            return (int)(value >> 1) ^ -(int)(value & 1);
        }
    }
}
