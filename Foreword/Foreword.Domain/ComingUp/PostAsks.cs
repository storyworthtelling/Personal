using System.Globalization;
using System.Text.Json;
using Foreword.Domain.Models;

namespace Foreword.Domain.ComingUp;

/// <summary>
/// Something a school, class or team asks for before an event, found by Post in mail or on a flyer: a slip to sign, a thing to
/// bring. <see cref="Event"/> is the calendar event's id, so the calendar says when it is now.
/// </summary>
public sealed record PostAsk(string Id, string Event, string Title, DateOnly On, string Do, DateOnly? By, string From)
{
    /// <summary>Post may have matched one day of a series, whose id is the series' own followed by the day.</summary>
    public bool IsAbout(CalendarEvent e) =>
        e.EventId.Length > 0 && (Event == e.EventId || Event.StartsWith(e.EventId + "_", StringComparison.Ordinal));
}

/// <summary>Post's list, as it crosses and as it is kept. The names are Post's (<c>FocusPhone/Codex.Domain/Post/PostAsks.cs</c>).</summary>
public static class PostAsks
{
    private const string DateFormat = "yyyy-MM-dd"; // not copy: a date format

    /// <returns>The lines that read, or null when it isn't a list at all, so what is kept is not written over.</returns>
    public static IReadOnlyList<PostAsk>? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                ? [.. document.RootElement.EnumerateArray().Select(ReadOne).OfType<PostAsk>()]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string Write(IReadOnlyList<PostAsk> asks) => JsonSerializer.Serialize(asks.Select(ask => new Dictionary<string, string?>
    {
        // not copy: wire names
        ["id"] = ask.Id,
        ["event"] = ask.Event,
        ["title"] = ask.Title,
        ["on"] = ask.On.ToString(DateFormat, CultureInfo.InvariantCulture),
        ["do"] = ask.Do,
        ["by"] = ask.By?.ToString(DateFormat, CultureInfo.InvariantCulture),
        ["from"] = ask.From,
    }));

    private static PostAsk? ReadOne(JsonElement item) =>
        item.ValueKind == JsonValueKind.Object
        && Text(item, "id") is { } id && Text(item, "event") is { } about && Text(item, "title") is { } title && Text(item, "do") is { } task
        && Day(item, "on") is { } on
            ? new PostAsk(id, about, title, on, task, Day(item, "by"), Text(item, "from") ?? string.Empty)
            : null;

    private static DateOnly? Day(JsonElement item, string name) =>
        DateOnly.TryParseExact(Text(item, name), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString()) ? value.GetString() : null;
}
