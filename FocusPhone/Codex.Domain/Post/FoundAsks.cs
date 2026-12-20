using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Codex.Domain.Timeline;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>
/// A request found in a message (Release 2, the owner's approved board 10): the words that ask (<see cref="Quote"/>, only when
/// the message really holds them), the work read from it, when it was found, and whether the calendar was clear that day for an
/// event (null when nobody could look, or for a task).
/// </summary>
public sealed record FoundAsk(
    string Id, string SourceId, string ContactKey, string? Quote, WorkReading Work, DateTimeOffset FoundAt, bool? Clashed);

/// <summary>
/// Requests found in messages, asked first (owner's ruling): a recent incoming text, or a person's mail, that may ask something
/// (<see cref="MayHold"/>, a cheap rule so most messages cost nothing) is read by Claude's fast tier (<see cref="Instruction"/>),
/// and a task or an invitation it finds (<see cref="Read"/>) waits on the Waiting page until the owner adds it, changes it or
/// says not now. Nothing is added without the owner's tap.
/// </summary>
public static partial class FoundAsks
{
    /// <summary>How far back a message is still worth asking about.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromDays(2);

    /// <summary>The most messages read in one pass, so a burst never runs up the bill.</summary>
    public const int MostAPass = 6;

    public const string Instruction = // not copy: a model prompt
        "You read one message the owner received and decide whether it asks the owner to do something, or invites them to something. " // not copy: a model prompt
        + "Answer with JSON only. When it does neither, or only shares news or thanks, answer {\"ask\":\"none\"}. " // not copy: a model prompt
        + "Otherwise answer {\"ask\":…,\"quote\":…,\"title\":…,\"day\":…,\"time\":…,\"band\":…,\"minutes\":…}. " // not copy: a model prompt
        + "ask: task when it asks the owner to do something, event when it invites them to something at a time. " // not copy: a model prompt
        + "quote: the sentence that asks, copied exactly from the message. " // not copy: a model prompt
        + "title: a short imperative line in the owner’s terms, under twelve words. " // not copy: a model prompt
        + "day: the date it is due or happens, yyyy-MM-dd, worked out from today’s date; null when the message gives none. " // not copy: a model prompt
        + "time: HH:mm in 24 hours; null when none is given. " // not copy: a model prompt
        + "band: morning, day or evening, where in the day a task belongs; null when unclear. " // not copy: a model prompt
        + "minutes: how long a task takes, a whole number from 5 to 240; null when you cannot tell. " // not copy: a model prompt
        + "Never invent a day or time the message does not give."; // not copy: a model prompt

    /// <summary>Whether a message's words might ask something: a request, an invitation, a reminder or a question.</summary>
    public static bool MayHold(string? words) =>
        !string.IsNullOrWhiteSpace(words) && AskShape().IsMatch(words.Replace('’', '\''));

    /// <summary>
    /// Whether a message is read for an ask: incoming, within <see cref="Recent"/>, a text or a mail judged a person's, never a
    /// one-time code, and with words that <see cref="MayHold"/> one.
    /// </summary>
    public static bool ShouldRead(TimelineItem item, DateTimeOffset now) =>
        item.Incoming
        && now - item.TimestampUtc <= Recent
        && (item.Kind == TimelineItemKind.Message || (item.Kind == TimelineItemKind.Email && item.MailClass == MailClass.Human))
        && !AccessCodes.IsCode(item)
        && MayHold(MessageWork.WordsOf(item));

    /// <summary>The message as Claude reads it: today's date, who wrote and their words.</summary>
    public static string Prompt(string from, string words, DateOnly today)
    {
        var cut = words.Length <= MessageWork.MostWords ? words : words[..MessageWork.MostWords];
        return $"Today is {today.ToString("dddd, yyyy-MM-dd", CultureInfo.InvariantCulture)}.\nFrom: {from}\n\n{cut}"; // not copy: a model prompt
    }

    /// <summary>
    /// Claude's reply as an ask, or null: no ask, a reply that won't read, an event with no day, or (for a mail,
    /// <paramref name="mailOnly"/>) an invitation, which the mail's own date offer already makes. A quote the message doesn't
    /// hold is left out rather than shown as the sender's words.
    /// </summary>
    public static FoundAsk? Read(string? reply, string words, DateOnly today, bool mailOnly)
    {
        if (Json(reply) is not { } root)
        {
            return null;
        }

        WorkKind? kind = Text(root, "ask") switch
        {
            "task" => WorkKind.Task, // not copy: wire words
            "event" => mailOnly ? null : WorkKind.Event, // not copy: wire words
            _ => null,
        };
        if (kind is not { } k)
        {
            return null;
        }

        var work = MessageWork.Read(k, reply, words, today);
        if (!work.Read || (k == WorkKind.Event && work.Day is null))
        {
            return null;
        }

        var quote = Text(root, "quote")?.Trim();
        var held = quote is { Length: > 0 } && Plain(words).Contains(Plain(quote), StringComparison.OrdinalIgnoreCase)
            ? Holding(words, quote)
            : null;
        return new FoundAsk(string.Empty, string.Empty, string.Empty, held, work, default, null);
    }

    /// <summary>An ask's id: a digest of its message's source id, so the same message is never asked twice.</summary>
    public static string IdFor(string sourceId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("ask:" + sourceId)))[..16]; // not copy: a digest's salt

    // The quote as the message spells it, so the sender's own apostrophes are shown.
    private static string Holding(string words, string quote)
    {
        var at = Plain(words).IndexOf(Plain(quote), StringComparison.OrdinalIgnoreCase);
        return words.Substring(at, quote.Length);
    }

    private static string Plain(string text) => text.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"');

    private static JsonElement? Json(string? reply)
    {
        if (string.IsNullOrWhiteSpace(reply))
        {
            return null;
        }

        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            return document.RootElement.ValueKind == JsonValueKind.Object ? document.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    [GeneratedRegex(
        @"\?|\b(?:can|could|would|will) (?:you|u|we)\b|\bplease\b|\bpls\b|\bdon'?t forget\b|\bremember to\b|\binvit\w*|\bjoin us\b|\bcome (?:to|over|for)\b|\bneed you\b|\bwant to (?:come|join)\b|\blet'?s\b|\bare you free\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AskShape();
}

/// <summary>What the Waiting page says of an ask (board 10).</summary>
public static class AskWords
{
    /// <summary>"Marta asked something of you": the first name, or "Someone" for a number or nothing.</summary>
    public static string Headline(string? name)
    {
        var first = name?.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var who = first is { Length: > 0 } && first.Any(char.IsLetter) ? first : "Someone";
        return $"{who} asked something of you";
    }

    /// <summary>The quote, then the work in words, then what happens next (or what the calendar holds).</summary>
    public static string Detail(FoundAsk ask, DateOnly today)
    {
        var said = ask.Work.Kind == WorkKind.Event ? Event(ask, today) : Task(ask.Work, today);
        return ask.Quote is { Length: > 0 } quote ? $"“{quote}” {said}" : said;
    }

    /// <summary>The add button's words.</summary>
    public static string Add(FoundAsk ask) => ask.Work.Kind == WorkKind.Event ? "Add to the calendar" : "Add the task";

    private static string Task(WorkReading work, DateOnly today)
    {
        var when = work.Day is { } day ? "for " + DayAndBand(day, work.Band, today) : "with no day";
        if (work.At is { } at)
        {
            when += ", before " + Clock(at);
        }
        var minutes = work.Minutes is { } m ? ", " + Quantities.Count(m, "minute") : string.Empty;
        return $"A task {when}{minutes}. Nothing goes to Foreword unless you add it.";
    }

    private static string Event(FoundAsk ask, DateOnly today)
    {
        var day = ask.Work.Day!.Value;
        var on = (day.DayNumber - today.DayNumber) switch
        {
            0 => "today",
            1 => "tomorrow",
            _ => "on " + MessageWork.DayWords(day, today),
        };
        var at = ask.Work.At is { } time ? " at " + Clock(time) : ", all day";
        var calendar = ask.Clashed switch
        {
            true => "Something else is already on your calendar that day.",
            false => "It’s clear on your calendar.",
            null => "Post couldn’t read your calendar, so the day hasn’t been checked.",
        };
        return $"An event {on}{at}. {calendar}";
    }

    private static string DayAndBand(DateOnly day, WorkBand? band, DateOnly today)
    {
        var ahead = day.DayNumber - today.DayNumber;
        if (ahead == 0)
        {
            return band switch
            {
                WorkBand.Morning => "this morning",
                WorkBand.Evening => "this evening",
                WorkBand.Day => "today, during the day",
                _ => "today",
            };
        }

        var name = ahead == 1 ? "tomorrow" : MessageWork.DayWords(day, today);
        return band switch
        {
            WorkBand.Morning => name + " morning",
            WorkBand.Evening => name + " evening",
            WorkBand.Day => name + ", during the day",
            _ => name,
        };
    }

    private static string Clock(TimeOnly time) => TimeFormats.Clock12(new DateTime(2000, 1, 1, time.Hour, time.Minute, 0));
}

/// <summary>
/// What Post remembers of the asks: those waiting on the Waiting page, and every message already read (asked about, answered or
/// found to hold nothing), so a message is read once. A waiting ask lets go after <see cref="Wait"/> or once its day has passed;
/// a read message is forgotten after <see cref="Remember"/>, well past <see cref="FoundAsks.Recent"/>.
/// </summary>
public sealed record AskBook(IReadOnlyList<FoundAsk> Waiting, IReadOnlyDictionary<string, DateTimeOffset> ReadAt)
{
    public static readonly TimeSpan Wait = TimeSpan.FromDays(14);
    public static readonly TimeSpan Remember = TimeSpan.FromDays(30);

    public static AskBook Empty { get; } = new([], new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal));

    public bool Unread(string sourceId) => !ReadAt.ContainsKey(sourceId);

    public AskBook Found(FoundAsk ask, DateTimeOffset now) =>
        new([.. Waiting.Where(waiting => waiting.Id != ask.Id), ask], WithRead(ask.SourceId, now));

    public AskBook ReadNothing(string sourceId, DateTimeOffset now) => this with { ReadAt = WithRead(sourceId, now) };

    public AskBook Answered(string id, DateTimeOffset now) => this with { Waiting = [.. Waiting.Where(ask => ask.Id != id)] };

    public AskBook Prune(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.LocalDateTime);
        return new(
            [.. Waiting.Where(ask => now - ask.FoundAt <= Wait && (ask.Work.Day is not { } day || day >= today))],
            ReadAt.Where(pair => now - pair.Value <= Remember).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal));
    }

    private Dictionary<string, DateTimeOffset> WithRead(string sourceId, DateTimeOffset now) =>
        new(ReadAt, StringComparer.Ordinal) { [sourceId] = now };
}

/// <summary>The ask book as JSON for the phone's preferences; anything unreadable is an empty book.</summary>
public static class AskBookCodec
{
    private sealed record Wire(List<WireAsk> Waiting, Dictionary<string, DateTimeOffset> Read);

    private sealed record WireAsk(
        string Id, string SourceId, string ContactKey, string? Quote, string Kind, string Title, string? Day, string? At,
        string? Band, int? Minutes, DateTimeOffset FoundAt, bool? Clashed);

    public static string Encode(AskBook book) => JsonSerializer.Serialize(new Wire(
        [.. book.Waiting.Select(ask => new WireAsk(ask.Id, ask.SourceId, ask.ContactKey, ask.Quote, ask.Work.Kind.ToString(),
            ask.Work.Title, ask.Work.Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ask.Work.At?.ToString("HH:mm", CultureInfo.InvariantCulture), ask.Work.Band?.ToString(), ask.Work.Minutes, ask.FoundAt, ask.Clashed))],
        new Dictionary<string, DateTimeOffset>(book.ReadAt)));

    public static AskBook Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return AskBook.Empty;
        }

        try
        {
            var wire = JsonSerializer.Deserialize<Wire>(json);
            if (wire?.Waiting is null || wire.Read is null)
            {
                return AskBook.Empty;
            }

            var waiting = new List<FoundAsk>();
            foreach (var ask in wire.Waiting)
            {
                if (!Enum.TryParse<WorkKind>(ask.Kind, out var kind) || string.IsNullOrWhiteSpace(ask.Title))
                {
                    continue;
                }

                DateOnly? day = DateOnly.TryParseExact(ask.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
                TimeOnly? at = TimeOnly.TryParseExact(ask.At, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
                WorkBand? band = Enum.TryParse<WorkBand>(ask.Band, out var b) ? b : null;
                waiting.Add(new FoundAsk(ask.Id, ask.SourceId, ask.ContactKey, ask.Quote,
                    new WorkReading(kind, ask.Title, day, at, band, ask.Minutes), ask.FoundAt, ask.Clashed));
            }

            return new AskBook(waiting, new Dictionary<string, DateTimeOffset>(wire.Read, StringComparer.Ordinal));
        }
        catch (JsonException)
        {
            return AskBook.Empty;
        }
    }
}
