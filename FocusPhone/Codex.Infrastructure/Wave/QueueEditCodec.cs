using System.Text.Json;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// The edit Score keeps beside each queue in its queue store (P14 C2): JSON of the run, who made it, when, and the order it
/// was. Nothing, or something that will not read, is no edit held: the next ask makes the stored order a phone edit again.
/// </summary>
public static class QueueEditCodec
{
    private const string RevisionField = "revision";
    private const string ByField = "by";
    private const string AtField = "at";
    private const string OrderField = "order";

    public static string Encode(QueueEdit edit)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json))
        {
            writer.WriteStartObject();
            writer.WriteNumber(RevisionField, edit.Revision);
            writer.WriteString(ByField, WaveCodec.Word(edit.By));
            writer.WriteNumber(AtField, edit.At.ToUnixTimeMilliseconds());
            writer.WritePropertyName(OrderField);
            writer.WriteStartArray();
            foreach (var id in edit.Order)
            {
                writer.WriteStringValue(id);
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(json.ToArray());
    }

    public static QueueEdit? Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty(RevisionField, out var revision) || revision.ValueKind != JsonValueKind.Number
                || !revision.TryGetInt64(out var run) || run < 0
                || !root.TryGetProperty(ByField, out var by) || by.ValueKind != JsonValueKind.String
                || !root.TryGetProperty(AtField, out var at) || at.ValueKind != JsonValueKind.Number || !at.TryGetInt64(out var moment)
                || !root.TryGetProperty(OrderField, out var order) || order.ValueKind != JsonValueKind.Array
                || order.EnumerateArray().Any(id => id.ValueKind != JsonValueKind.String))
            {
                return null;
            }
            var side = Array.IndexOf([WaveCodec.Word(WaveSide.Phone), WaveCodec.Word(WaveSide.Watch)], by.GetString());
            if (side < 0)
            {
                return null;
            }
            return new QueueEdit(run, (WaveSide)side, DateTimeOffset.FromUnixTimeMilliseconds(moment), [.. order.EnumerateArray().Select(id => id.GetString()!)]);
        }
        catch (Exception e) when (e is JsonException or ArgumentOutOfRangeException)
        {
            // Garble, or a moment no clock holds: no edit is held, and the stored order becomes a phone edit again.
            return null;
        }
    }
}
