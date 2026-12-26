using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Codex.Domain.Post;

/// <summary>
/// One thing a message asks a parent to do before an event: a slip to sign, a thing to bring. <see cref="By"/> is the day it is
/// due when the message says, never one worked out.
/// </summary>
public sealed record EventAsk(string Do, DateOnly? By)
{
    public const int Most = 5;
    public const int MaxText = 80;

    // Words two ways of saying one thing differ by.
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "of", "at", "for", "to", "in", "on", "with", "your", "their", "her", "his", "by", "back", "please", // not copy: words looked for in a message
        "bring", "find", "get", "send", "take", "return", "sign", "signed", "wear", "pack",
    };

    /// <summary>The asks in one event of a reply. Anything that won't read is left out, and the event still stands.</summary>
    public static IReadOnlyList<EventAsk> ReadAll(JsonElement item, DateOnly sent, DateOnly lastDay)
    {
        if (!item.TryGetProperty("asks", out var list) || list.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var found = new List<EventAsk>();
        foreach (var one in list.EnumerateArray())
        {
            if (found.Count == Most)
            {
                break;
            }

            if (one.ValueKind != JsonValueKind.Object || Text(one, "do")?.Trim().TrimEnd('.') is not { Length: > 0 } words)
            {
                continue;
            }

            words = char.ToUpperInvariant(words[0]) + words[1..];
            DateOnly? by = DateOnly.TryParseExact(Text(one, "by"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var due) // not copy: a date format
                && due >= sent && due <= lastDay ? due : null;
            found.Add(new EventAsk(words.Length <= MaxText ? words : words[..(MaxText - 1)].TrimEnd() + "…", by));
        }

        return found;
    }

    /// <summary>Whether two messages about one event ask for the same thing, however each words it.</summary>
    public bool SameAs(EventAsk other)
    {
        var ours = Words(Do);
        var theirs = Words(other.Do);
        var shared = ours.Intersect(theirs).Count();
        return string.Equals(Do, other.Do, StringComparison.OrdinalIgnoreCase)
            || (shared > 0 && (ours.SetEquals(theirs) || (shared >= 2 && shared * 2 >= Math.Min(ours.Count, theirs.Count))));
    }

    private static HashSet<string> Words(string text) =>
        Regex.Matches(text.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(match => match.Value).Where(word => !Filler.Contains(word)).ToHashSet(StringComparer.Ordinal);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>
/// What a message asked for beside the calendar event it is about, kept with the change book on this phone: nothing marks the
/// event itself. The property names are stored, so they are frozen.
/// </summary>
public sealed record EventNote(string CalendarId, string EventId, string SourceId, string Title, DateOnly On, bool School, IReadOnlyList<NotedAsk> Asks);

/// <summary>One ask and the id Foreword knows it by, the same on every calendar the event is on.</summary>
public sealed record NotedAsk(string Id, EventAsk Ask);

/// <summary>
/// Post's standing list of asks for Foreword, which makes tasks of them a week ahead. An explicit receiver, a signature
/// permission and an integer version, as every contract between the apps is; Foreword's identity file holds the same names.
/// </summary>
public static class PostAsksContract
{
    public const string Package = "com.storyworthtelling.dailyloader";
    public const string Receiver = Package + ".PostAsksReceiver";
    public const string Action = Package + ".action.POST_ASKS";
    public const string Permission = Package + ".RECEIVE_POST_ASKS";

    // not copy: the wire name of the one extra, a JSON list
    public const string AsksExtra = "asks";

    public const int MaxAsks = 60;
}

public static class PostAskFrom
{
    // not copy: wire values, where the ask came from
    public const string School = "school";
    public const string Mail = "mail";
    public const string Flyer = "flyer";
}

/// <summary>One line of the list: an ask, and the calendar event it is about.</summary>
public sealed record PostAsk(string Id, string Event, string Title, DateOnly On, string Do, DateOnly? By, string From);

public static class PostAsks
{
    // not copy: the start of a flyer's source id, and a date format
    private const string FlyerSource = "flyer:";
    private const string DateFormat = "yyyy-MM-dd";

    private const int MaxTitle = 120;

    /// <summary>
    /// The book with an event's asks noted. A later message about the same event adds only what the earlier ones didn't ask for,
    /// and says when an ask is due if they didn't.
    /// </summary>
    public static PostChangeBook Note(PostChangeBook book, string sourceId, string calendarId, string eventId, ExtractedEvent item)
    {
        if (item.Asks.Count == 0)
        {
            return book;
        }

        var notes = book.Notes.ToList();
        var fresh = new List<NotedAsk>();
        foreach (var ask in item.Asks)
        {
            var known = false;
            for (var at = 0; at < notes.Count && !known; at++)
            {
                var note = notes[at];
                if (note.CalendarId != calendarId || note.EventId != eventId || note.Asks.FirstOrDefault(noted => noted.Ask.SameAs(ask)) is not { } same)
                {
                    continue;
                }

                known = true;
                if (same.Ask.By is null && ask.By is not null)
                {
                    notes[at] = note with { Asks = [.. note.Asks.Select(noted => noted == same ? noted with { Ask = noted.Ask with { By = ask.By } } : noted)] };
                }
            }

            if (!known && fresh.All(noted => !noted.Ask.SameAs(ask)))
            {
                fresh.Add(new NotedAsk(IdOf(sourceId, ask), ask));
            }
        }

        if (fresh.Count > 0)
        {
            notes.Add(new EventNote(calendarId, eventId, sourceId, item.Title, item.StartsOn, item.School, fresh));
        }

        return book with { Notes = notes };
    }

    /// <summary>Everything still standing, soonest first.</summary>
    public static IReadOnlyList<PostAsk> From(PostChangeBook book) =>
    [
        .. book.Notes
            .SelectMany(note => note.Asks.Select(noted => new PostAsk(
                noted.Id, note.EventId, note.Title.Length <= MaxTitle ? note.Title : note.Title[..MaxTitle], note.On, noted.Ask.Do, noted.Ask.By,
                note.SourceId.StartsWith(FlyerSource, StringComparison.Ordinal) ? PostAskFrom.Flyer : note.School ? PostAskFrom.School : PostAskFrom.Mail)))
            .OrderBy(ask => ask.On)
            .TakeLast(PostAsksContract.MaxAsks),
    ];

    public static string Write(IReadOnlyList<PostAsk> asks)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartArray();
            foreach (var ask in asks)
            {
                writer.WriteStartObject();
                writer.WriteString("id", ask.Id);
                writer.WriteString("event", ask.Event);
                writer.WriteString("title", ask.Title);
                writer.WriteString("on", ask.On.ToString(DateFormat, CultureInfo.InvariantCulture));
                writer.WriteString("do", ask.Do);
                if (ask.By is { } by)
                {
                    writer.WriteString("by", by.ToString(DateFormat, CultureInfo.InvariantCulture));
                }

                writer.WriteString("from", ask.From);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static string IdOf(string sourceId, EventAsk ask) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sourceId + "\n" + ask.Do.ToLowerInvariant())))[..16];
}
