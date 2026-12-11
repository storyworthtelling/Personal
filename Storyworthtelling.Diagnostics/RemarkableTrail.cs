using System.Text.Json;

namespace Storyworthtelling.Diagnostics;

/// <summary>
/// What the reMarkable cloud said, in words a weekly reader can act on without a value in them. The cloud's list, read and
/// delete routes have never been confirmed, so a failure has to carry what a fix needs: the step, the status, the method, the
/// route with every id left out, the methods the route allows, and the <i>shape</i> of the reply (a JSON object's key names, a
/// text's size and line count), never its values, which can hold a document's title, an id or a token.
/// </summary>
public static class RemarkableTrail
{
    private const int MaxKeys = 12;
    private const int MaxKeyLength = 24;

    /// <summary>A route with the id or hash after <c>/files/</c> left out: <c>/sync/v3/files/{id}</c>.</summary>
    public static string Route(string path)
    {
        const string marker = "/files/";
        var at = path.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? path : string.Concat(path.AsSpan(0, at + marker.Length), "{id}");
    }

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

    /// <summary>One refused or failed call: <c>REMARKABLE sync trash: HTTP 412 [PUT /sync/v3/root; allows GET] body=json{error}</c>.</summary>
    public static string Failure(string layer, string step, int status, string method, string path, string? allow, string? body)
    {
        var allows = string.IsNullOrWhiteSpace(allow) ? string.Empty : "; allows " + new string(allow.Where(character => char.IsAsciiLetter(character) || character is ',' or ' ').ToArray()).Trim();
        return $"REMARKABLE {layer} {step}: HTTP {status} [{method} {Route(path)}{allows}] body={BodyShape(body)}";
    }
}
