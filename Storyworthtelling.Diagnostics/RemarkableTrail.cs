using System.Text.Json;

namespace Storyworthtelling.Diagnostics;

/// <summary>
/// The shape of a reply the reMarkable cloud gave and the sync client could not read as an index (a JSON object's key names,
/// a text's size and line count), never its values, which can hold a document's title, an id or a token. A <i>refused</i>
/// call's reply is logged whole, redacted, by <c>Storyworthtelling.Remarkable.RemarkableReply</c>.
/// </summary>
public static class RemarkableTrail
{
    private const int MaxKeys = 12;
    private const int MaxKeyLength = 24;

    /// <summary>The shape of a reply: its keys when it is a JSON object, never a value.</summary>
    public static string BodyShape(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "empty";
        }

        try
        {
            using var parsed = JsonDocument.Parse(body);
            switch (parsed.RootElement.ValueKind)
            {
                case JsonValueKind.Object:
                    var keys = parsed.RootElement.EnumerateObject()
                        .Select(property => property.Name)
                        .Where(name => name.Length <= MaxKeyLength && name.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
                        .Take(MaxKeys);
                    return "json{" + string.Join(',', keys) + "}";
                case JsonValueKind.Array:
                    return $"json[{parsed.RootElement.GetArrayLength()}]";
                default:
                    return "json-" + parsed.RootElement.ValueKind.ToString().ToLowerInvariant();
            }
        }
        catch (JsonException)
        {
            return $"text {body.Length}B {body.Count(character => character == '\n') + 1} lines";
        }
    }
}
