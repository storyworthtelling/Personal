using System.Text.Json;

namespace Codex.Domain.Post;

/// <summary>How sure the reading says it is. A reply that does not say is Low, never High.</summary>
public enum EventConfidence
{
    Low,
    Medium,
    High,
}

/// <summary>
/// A series a message states, such as weekly practice. Only daily and weekly are read: they are what a school, a team, a
/// church and a daycare send, and anything else is left as no series rather than guessed, since a wrong series is hard to undo.
/// </summary>
public sealed record EventRepeat(int Interval, string Frequency, IReadOnlyList<string> Days, DateOnly? Until, int? Count)
{
    public const int MaxCount = 60;
    public const int DefaultWeeks = 12;

    /// <summary>
    /// The iCalendar rule. A timed series ends at the end of its last local day, written in UTC as the standard asks of a
    /// series that starts at a zoned time; an all-day series ends on a date.
    /// </summary>
    public string Rule(bool allDay, TimeZoneInfo zone)
    {
        var parts = new List<string> { "FREQ=" + Frequency };
        if (Interval > 1)
        {
            parts.Add("INTERVAL=" + Interval);
        }

        if (Frequency == "WEEKLY" && Days.Count > 0)
        {
            parts.Add("BYDAY=" + string.Join(',', Days));
        }

        if (Count is { } count)
        {
            parts.Add("COUNT=" + count);
        }
        else if (Until is { } until)
        {
            if (allDay)
            {
                parts.Add("UNTIL=" + until.ToString("yyyyMMdd"));
            }
            else
            {
                var local = until.ToDateTime(new TimeOnly(23, 59, 59), DateTimeKind.Unspecified);
                var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
                parts.Add("UNTIL=" + utc.ToString("yyyyMMdd'T'HHmmss'Z'"));
            }
        }

        return string.Join(';', parts);
    }
}

/// <summary>
/// One dated occasion a message proposes. <see cref="Who"/> is only the model's own words about whom it concerns; the girl is
/// decided by <see cref="ChildMatch"/>, which reads the message itself.
/// </summary>
public sealed record ExtractedEvent(
    string Title,
    DateOnly StartsOn,
    TimeOnly? StartsAt,
    TimeOnly? EndsAt,
    DateOnly? EndsOn,
    string? Location,
    EventRepeat? Repeat,
    string? Who,
    EventConfidence Confidence)
{
    /// <summary>What it asks a parent to do beforehand: a slip to sign, a thing to bring.</summary>
    public IReadOnlyList<EventAsk> Asks { get; init; } = [];

    /// <summary>A school or daycare sent or holds it, by the reader's word.</summary>
    public bool School { get; init; }

    public bool AllDay => StartsAt is null;

    public ProposedEvent AsProposal() => new(Title, StartsOn, StartsAt);
}

/// <summary>
/// Reads the events a model found in one message. Like the rest of the mail reading, nothing here throws, and a doubtful
/// event is left out rather than written: an event with no title or no day, a day that has gone, or one more than a year away
/// (a year the model supplied wrongly looks exactly like that).
/// </summary>
public static class EventExtraction
{
    public const int MaxEvents = 12;
    private const int MaxDaysAhead = 366;

    public static IReadOnlyList<ExtractedEvent> Parse(string? reply, DateOnly sent)
    {
        var json = ExtractJson(reply);
        if (json is null)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            return ReadAll(document.RootElement, sent);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The events in an already-parsed reply: the <c>events</c> list, or the older single <c>event</c>.</summary>
    public static IReadOnlyList<ExtractedEvent> ReadAll(JsonElement root, DateOnly sent)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

        var found = new List<ExtractedEvent>();
        if (root.TryGetProperty("events", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (found.Count < MaxEvents && ReadOne(item, sent) is { } one)
                {
                    found.Add(one);
                }
            }
        }
        else if (root.TryGetProperty("event", out var single) && ReadOne(single, sent) is { } only)
        {
            found.Add(only);
        }

        return found;
    }

    private static ExtractedEvent? ReadOne(JsonElement item, DateOnly sent)
    {
        if (item.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var title = Text(item, "title")?.Trim();
        if (string.IsNullOrWhiteSpace(title) || !DateOnly.TryParse(Text(item, "startsOn"), out var startsOn))
        {
            return null;
        }

        if (startsOn < sent.AddDays(-1) || startsOn > sent.AddDays(MaxDaysAhead))
        {
            return null;
        }

        TimeOnly? startsAt = TimeOnly.TryParse(Text(item, "startsAt"), out var start) ? start : null;
        TimeOnly? endsAt = startsAt is { } begins && TimeOnly.TryParse(Text(item, "endsAt"), out var end) && end > begins ? end : null;
        DateOnly? endsOn = DateOnly.TryParse(Text(item, "endsOn"), out var lastDay) && lastDay > startsOn && lastDay <= startsOn.AddDays(30) ? lastDay : null;

        return new ExtractedEvent(
            title, startsOn, startsAt, endsAt, endsOn,
            Clean(Text(item, "location")), ReadRepeat(item, startsOn), Clean(Text(item, "who")), ReadConfidence(item))
        {
            Asks = EventAsk.ReadAll(item, sent, endsOn ?? startsOn),
            School = item.TryGetProperty("school", out var school) && school.ValueKind == JsonValueKind.True,
        };
    }

    private static EventRepeat? ReadRepeat(JsonElement item, DateOnly startsOn)
    {
        if (!item.TryGetProperty("repeat", out var repeat) || repeat.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var frequency = Text(repeat, "every")?.Trim().ToLowerInvariant() switch
        {
            "week" => "WEEKLY",
            "day" => "DAILY",
            _ => null,
        };
        if (frequency is null)
        {
            return null;
        }

        var days = new List<string>();
        if (frequency == "WEEKLY" && repeat.TryGetProperty("days", out var named) && named.ValueKind == JsonValueKind.Array)
        {
            foreach (var day in named.EnumerateArray())
            {
                var code = day.ValueKind == JsonValueKind.String ? day.GetString()?.ToUpperInvariant() : null;
                if (code is "MO" or "TU" or "WE" or "TH" or "FR" or "SA" or "SU" && !days.Contains(code))
                {
                    days.Add(code);
                }
            }
        }

        int? count = repeat.TryGetProperty("count", out var number) && number.TryGetInt32(out var asked) && asked > 0 ? Math.Min(asked, EventRepeat.MaxCount) : null;
        DateOnly? until = DateOnly.TryParse(Text(repeat, "until"), out var last) && last >= startsOn ? last : null;
        if (count is null && until is null)
        {
            until = startsOn.AddDays(7 * EventRepeat.DefaultWeeks - 1);
        }

        var interval = repeat.TryGetProperty("interval", out var gap) && gap.TryGetInt32(out var every) && every is > 0 and <= 4 ? every : 1;
        return new EventRepeat(interval, frequency, days, count is null ? until : null, count);
    }

    private static EventConfidence ReadConfidence(JsonElement item) =>
        Text(item, "confidence")?.Trim().ToLowerInvariant() switch
        {
            "high" => EventConfidence.High,
            "medium" => EventConfidence.Medium,
            _ => EventConfidence.Low,
        };

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? ExtractJson(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return null;
        }

        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        return start >= 0 && end > start ? reply[start..(end + 1)] : null;
    }
}
