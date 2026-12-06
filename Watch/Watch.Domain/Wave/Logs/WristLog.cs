using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Watch.Domain.Updates;

namespace Watch.Domain.Wave.Logs;

/// <summary>How loud a line of the wrist's log is: Wave writes only these two.</summary>
public enum WristLevel
{
    Info,
    Warn,
}

/// <summary>One line of Wave's own log on the watch: its level, when the watch wrote it, and the line WaveLog wrote.</summary>
public sealed record WristLine(WristLevel Level, DateTimeOffset At, string Text);

/// <summary>
/// A batch of the wrist's log for Score (P14 C4, the owner's request), named by the wrist (<paramref name="Id"/>), with how
/// many lines the wrist dropped since the last batch went (<paramref name="Dropped"/>).
/// </summary>
public sealed record WristLogBatch(string Id, int Dropped, IReadOnlyList<WristLine> Lines)
{
    public string Path => WatchIdentity.WaveLogPath;
}

/// <summary>The relay's bounds, chosen, not measured: small, since a watch's memory is, and one message per batch.</summary>
public static class WristLogLimits
{
    /// <summary>The most lines the ring holds.</summary>
    public const int RingLines = 200;

    /// <summary>The most the ring holds, in UTF-8 bytes of its lines.</summary>
    public const int RingBytes = 32 * 1024;

    /// <summary>The longest line, in characters; a longer one is cut.</summary>
    public const int LineChars = 1000;

    /// <summary>The most lines one batch carries.</summary>
    public const int BatchLines = 100;

    /// <summary>The most one batch carries, in UTF-8 bytes of its lines, so the encoded batch keeps to <see cref="WristLogCodec.MaxBytes"/>.</summary>
    public const int BatchBytes = 24 * 1024;
}

/// <summary>
/// The relay's codec (P14 C4): UTF-8 JSON with an integer <c>v</c> and a <c>kind</c>, read on <see cref="WatchIdentity.WaveLogPath"/>
/// only, as strict as every Wave contract: a newer <c>v</c> is refused before anything else is read, and a missing, extra or
/// malformed field refuses the whole batch. A line is one line: no control character.
/// </summary>
public static class WristLogCodec
{
    public const int Version = 1;

    /// <summary>The most one encoded batch may be: within the Data Layer's message.</summary>
    public const int MaxBytes = 64 * 1024;

    // Wire words, frozen.
    public const string VersionField = "v";
    public const string KindField = "kind";
    public const string LinesKind = "lines";
    public const string IdField = "id";
    public const string DroppedField = "dropped";
    public const string LinesField = "lines";
    public const string LevelField = "level";
    public const string AtField = "at";
    public const string TextField = "text";

    // Wire words, frozen, in the enum's order.
    private static readonly string[] LevelWords = ["info", "warn"];

    private static readonly string[] BatchFields = [VersionField, KindField, IdField, DroppedField, LinesField];

    private static readonly string[] LineFields = [LevelField, AtField, TextField];

    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Encode(WristLogBatch batch)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, Version);
            writer.WriteString(KindField, LinesKind);
            writer.WriteString(IdField, batch.Id);
            writer.WriteNumber(DroppedField, batch.Dropped);
            writer.WriteStartArray(LinesField);
            foreach (var line in batch.Lines)
            {
                writer.WriteStartObject();
                writer.WriteString(LevelField, LevelWords[(int)line.Level]);
                writer.WriteNumber(AtField, line.At.ToUnixTimeMilliseconds());
                writer.WriteString(TextField, line.Text);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return json.ToArray();
    }

    /// <summary>The batch that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<WristLogBatch> Decode(string? path, byte[]? bytes) =>
        DecodeOn(WatchIdentity.WaveLogPath, WaveIds.IsAct, path, bytes);

    /// <summary>
    /// The batch that arrived on <paramref name="path"/> when only <paramref name="expected"/> carries this relay, named by an id
    /// <paramref name="isId"/> accepts: Wave's relay, and Beat's on its own path (<c>BeatLogCodec</c>).
    /// </summary>
    internal static ContractRead<WristLogBatch> DecodeOn(string expected, Func<string?, bool> isId, string? path, byte[]? bytes)
    {
        if (!string.Equals(path, expected, StringComparison.Ordinal) || bytes is null || bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            return ContractRead<WristLogBatch>.Refused(ContractRefusal.Unreadable, 0);
        }
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ContractRead<WristLogBatch>.Refused(ContractRefusal.Unreadable, 0);
            }
            var version = ContractVersion.Of(root, VersionField);
            if (version <= 0)
            {
                return ContractRead<WristLogBatch>.Refused(ContractRefusal.Unreadable, 0);
            }
            if (version > Version)
            {
                return ContractRead<WristLogBatch>.Refused(ContractRefusal.Newer, version);
            }
            var batch = Read(root, isId);
            return batch is null ? ContractRead<WristLogBatch>.Refused(ContractRefusal.Unreadable, version) : ContractRead<WristLogBatch>.Read(batch, version);
        }
        catch (JsonException)
        {
            // Not JSON: nothing in it can be trusted, so it is refused as unreadable.
            return ContractRead<WristLogBatch>.Refused(ContractRefusal.Unreadable, 0);
        }
    }

    /// <summary>A line as the relay carries it: 1 to <see cref="WristLogLimits.LineChars"/> characters, none a control character.</summary>
    public static bool IsLine(string? text) =>
        text is { Length: > 0 and <= WristLogLimits.LineChars } && !text.Any(char.IsControl);

    private static WristLogBatch? Read(JsonElement root, Func<string?, bool> isId)
    {
        if (!Exactly(root, BatchFields)
            || !root.TryGetProperty(KindField, out var kind) || kind.ValueKind != JsonValueKind.String || kind.GetString() != LinesKind
            || !root.TryGetProperty(IdField, out var id) || id.ValueKind != JsonValueKind.String || !isId(id.GetString())
            || !root.TryGetProperty(DroppedField, out var dropped) || dropped.ValueKind != JsonValueKind.Number || !dropped.TryGetInt32(out var lost) || lost < 0
            || !root.TryGetProperty(LinesField, out var array) || array.ValueKind != JsonValueKind.Array || array.GetArrayLength() > WristLogLimits.BatchLines)
        {
            return null;
        }
        var lines = new List<WristLine>();
        foreach (var each in array.EnumerateArray())
        {
            if (ReadLine(each) is not { } line)
            {
                return null;
            }
            lines.Add(line);
        }
        return new WristLogBatch(id.GetString()!, lost, lines);
    }

    private static WristLine? ReadLine(JsonElement line)
    {
        if (line.ValueKind != JsonValueKind.Object || !Exactly(line, LineFields)
            || !line.TryGetProperty(LevelField, out var level) || level.ValueKind != JsonValueKind.String
            || Array.IndexOf(LevelWords, level.GetString()) is var said && said < 0
            || !line.TryGetProperty(AtField, out var at) || at.ValueKind != JsonValueKind.Number || !at.TryGetInt64(out var milliseconds)
            || milliseconds < 0 || milliseconds > DateTimeOffset.MaxValue.ToUnixTimeMilliseconds()
            || !line.TryGetProperty(TextField, out var text) || text.ValueKind != JsonValueKind.String || !IsLine(text.GetString()))
        {
            return null;
        }
        return new WristLine((WristLevel)said, DateTimeOffset.FromUnixTimeMilliseconds(milliseconds), text.GetString()!);
    }

    // The fields named, each once, and no other.
    private static bool Exactly(JsonElement element, string[] fields)
    {
        var names = element.EnumerateObject().Select(property => property.Name).ToList();
        return names.Count == fields.Length && names.Distinct(StringComparer.Ordinal).Count() == names.Count
            && names.All(name => fields.Contains(name, StringComparer.Ordinal));
    }
}

/// <summary>
/// What the wrist holds of its own log until Score can take it (P14 C4): a ring in memory, never on disk, capped by lines
/// and by bytes, the oldest going first. Every line is made one line (a line break written " | ", any other control character
/// a space) and no longer than <see cref="WristLogLimits.LineChars"/>. Everything lost is counted and handed over with the next
/// batch; a batch that couldn't be sent is dropped and counted, never sent again. Shared by every thread that logs, so locked.
/// </summary>
public sealed class WristLogRing(int lines = WristLogLimits.RingLines, int bytes = WristLogLimits.RingBytes)
{
    private readonly Lock gate = new();
    private readonly Queue<(WristLine Line, int Bytes)> held = new();
    private int heldBytes;
    private int dropped;

    public int Count
    {
        get
        {
            lock (gate)
            {
                return held.Count;
            }
        }
    }

    public void Add(WristLevel level, DateTimeOffset at, string text)
    {
        var line = OneLine(text);
        if (line.Length == 0)
        {
            return;
        }
        var size = Encoding.UTF8.GetByteCount(line);
        lock (gate)
        {
            held.Enqueue((new WristLine(level, at, line), size));
            heldBytes += size;
            while (held.Count > lines || heldBytes > bytes)
            {
                heldBytes -= held.Dequeue().Bytes;
                dropped++;
            }
        }
    }

    /// <summary>The oldest lines, within a batch's share, and what was dropped since the last; null with nothing to tell.</summary>
    public WristLogBatch? Take(string id)
    {
        lock (gate)
        {
            if (held.Count == 0 && dropped == 0)
            {
                return null;
            }
            var batch = new List<WristLine>();
            var size = 0;
            while (held.Count > 0 && batch.Count < WristLogLimits.BatchLines && size + held.Peek().Bytes <= WristLogLimits.BatchBytes)
            {
                var (line, lineBytes) = held.Dequeue();
                heldBytes -= lineBytes;
                size += lineBytes;
                batch.Add(line);
            }
            var lost = dropped;
            dropped = 0;
            return new WristLogBatch(id, lost, batch);
        }
    }

    /// <summary>A batch that couldn't be sent: its lines are counted as dropped, with what it already counted.</summary>
    public void Lost(WristLogBatch batch)
    {
        lock (gate)
        {
            dropped += batch.Lines.Count + batch.Dropped;
        }
    }

    public override string ToString() => $"WristLogRing {{ {Count} lines }}";

    private static string OneLine(string text)
    {
        var builder = new StringBuilder(Math.Min(text.Length, WristLogLimits.LineChars + 8));
        foreach (var character in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            if (character == '\n')
            {
                builder.Append(" | ");
            }
            else
            {
                builder.Append(char.IsControl(character) ? ' ' : character);
            }
            if (builder.Length >= WristLogLimits.LineChars)
            {
                break;
            }
        }
        var line = builder.ToString().Trim();
        return line.Length > WristLogLimits.LineChars ? line[..WristLogLimits.LineChars] : line;
    }
}
