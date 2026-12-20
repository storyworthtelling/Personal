using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Storyworthtelling.Time;

namespace Codex.Domain.Post;

/// <summary>What a message is being turned into (Release 2, the owner's approved board 8).</summary>
public enum WorkKind
{
    Task,
    Event,
    Chore,
}

/// <summary>Where in the day a task belongs, as Foreword's three bands.</summary>
public enum WorkBand
{
    Morning,
    Day,
    Evening,
}

/// <summary>
/// One message read as a piece of work: its words, and the day, time, band and minutes where the message said them.
/// <see cref="Read"/> is false when Claude's reading was not used (no key, a failure, an unreadable reply), so the title is
/// the message's own first words.
/// </summary>
public sealed record WorkReading(WorkKind Kind, string Title, DateOnly? Day, TimeOnly? At, WorkBand? Band, int? Minutes, bool Read = true);

/// <summary>A task or chore as it crosses to Foreword. <see cref="Id"/> is a digest, never Post's source id.</summary>
public sealed record MessageWorkPayload(string Id, string Kind, string Title, string? Day, string? Band, int? Minutes);

/// <summary>
/// Post's tasks and chores for Foreword (Release 2). An explicit receiver, a signature permission and an integer version, as
/// every contract between the apps is; the names match Foreword's identity file, and RepoGuards reads both. The broadcast is
/// ordered, and Foreword answers <see cref="Kept"/> once the task or chore is on its list.
/// </summary>
public static class MessageWorkContract
{
    public const string Package = "com.storyworthtelling.dailyloader";
    public const string Receiver = Package + ".PostWorkReceiver";
    public const string Action = Package + ".action.POST_WORK";
    public const string Permission = Package + ".RECEIVE_POST_WORK";

    // not copy: the wire names of the extras
    public const string IdExtra = "id";
    public const string KindExtra = "kind";
    public const string TitleExtra = "title";
    public const string DayExtra = "day";
    public const string BandExtra = "band";
    public const string MinutesExtra = "minutes";

    /// <summary>The result code Foreword answers when it kept the work (Android's RESULT_OK).</summary>
    public const int Kept = -1;
}

/// <summary>
/// A message turned into a task, an event or a chore (Release 2, the owner's approved boards 8 and 9). Claude's fast tier reads
/// the message (<see cref="Prompt"/>), <see cref="Read"/> takes its reply, the read-back says it in words (<see cref="Rows"/>),
/// and the owner changes anything before it is added. Nothing is added without the owner's tap.
/// </summary>
public static partial class MessageWork
{
    /// <summary>The longest a title runs, cut between words.</summary>
    public const int MostTitle = 120;

    /// <summary>The most of a message's words sent to be read.</summary>
    public const int MostWords = 4_000;

    /// <summary>The minutes a task or chore may be given.</summary>
    public static IReadOnlyList<int> MinutesOnOffer { get; } = [10, 15, 20, 30, 45, 60, 90, 120];

    public const string Instruction = // not copy: a model prompt
        "You read one message the owner received and turn it into a single piece of work for them. "
        + "Answer with JSON only: {\"title\":…,\"day\":…,\"time\":…,\"band\":…,\"minutes\":…}. " // not copy: a model prompt
        + "title: a short imperative line in the owner’s terms, under twelve words, naming the thing to do or the occasion. " // not copy: a model prompt
        + "day: the date it is due or happens, yyyy-MM-dd, worked out from today’s date; null when the message gives none. " // not copy: a model prompt
        + "time: the time it happens or must be done by, HH:mm in 24 hours; null when none is given. " // not copy: a model prompt
        + "band: morning, day or evening, where in the day a task belongs; null when unclear. " // not copy: a model prompt
        + "minutes: how long it takes, a whole number from 5 to 240; null when you cannot tell. " // not copy: a model prompt
        + "Never invent a day or time the message does not give."; // not copy: a model prompt

    /// <summary>A message's words to read: a mail's subject over its body, a text's words, a call note's note; null when it has none.</summary>
    public static string? WordsOf(Codex.Domain.Timeline.TimelineItem item)
    {
        var body = item.Body ?? item.Snippet;
        var words = string.IsNullOrWhiteSpace(item.Subject) ? body : item.Subject.Trim() + "\n" + body;
        return string.IsNullOrWhiteSpace(words) ? null : words.Trim();
    }

    /// <summary>The message as Claude reads it: what it is being turned into, today's date, who wrote and their words.</summary>
    public static string Prompt(WorkKind kind, string from, string words, DateOnly today)
    {
        var what = kind switch
        {
            WorkKind.Event => "an event on the calendar", // not copy: a model prompt
            WorkKind.Chore => "a household chore", // not copy: a model prompt
            _ => "a task", // not copy: a model prompt
        };
        var cut = words.Length <= MostWords ? words : words[..MostWords];
        return $"Turn this into {what}.\nToday is {today.ToString("dddd, yyyy-MM-dd", CultureInfo.InvariantCulture)}.\nFrom: {from}\n\n{cut}"; // not copy: a model prompt
    }

    /// <summary>
    /// Claude's reply as a reading. A reply that won't read gives the message's own first words and nothing else; a day before
    /// today, a band that isn't one of the three, or minutes outside 5 to 240 are dropped rather than guessed at.
    /// </summary>
    public static WorkReading Read(WorkKind kind, string? reply, string words, DateOnly today)
    {
        var fallback = new WorkReading(kind, Cut(FirstLine(words)), null, null, null, null, Read: false);
        if (Json(reply) is not { } root)
        {
            return fallback;
        }

        var title = Text(root, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            return fallback;
        }

        DateOnly? day = DateOnly.TryParseExact(Text(root, "day"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d >= today
            ? d
            : null;
        TimeOnly? at = TimeOnly.TryParseExact(Text(root, "time"), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t : null;
        WorkBand? band = Text(root, "band") switch
        {
            "morning" => WorkBand.Morning, // not copy: wire words
            "day" => WorkBand.Day, // not copy: wire words
            "evening" => WorkBand.Evening, // not copy: wire words
            _ => null,
        };
        int? minutes = root.TryGetProperty("minutes", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var n) && n is >= 5 and <= 240
            ? n
            : null;

        return new WorkReading(kind, Cut(title.Trim()), day, at, kind == WorkKind.Task ? band : null, kind == WorkKind.Event ? null : minutes);
    }

    /// <summary>The read-back (board 9): each line's label and what it says.</summary>
    public static IReadOnlyList<(string Label, string Value)> Rows(WorkReading reading, DateOnly today) => reading.Kind switch
    {
        WorkKind.Event =>
        [
            ("Event", reading.Title),
            ("Day", DayWords(reading.Day, today)),
            ("Time", reading.At is { } at ? Clock(at) : "All day"),
        ],
        WorkKind.Chore =>
        [
            ("Chore", reading.Title),
            ("Minutes", MinutesWords(reading.Minutes)),
        ],
        _ =>
        [
            ("Task", reading.Title),
            ("Day", DayWords(reading.Day, today)),
            ("When", WhenWords(reading.Band, reading.At)),
            ("Minutes", MinutesWords(reading.Minutes)),
        ],
    };

    /// <summary>Today, Tomorrow, the weekday within the week, else the date.</summary>
    public static string DayWords(DateOnly? day, DateOnly today)
    {
        if (day is not { } d)
        {
            return "No day";
        }

        var ahead = d.DayNumber - today.DayNumber;
        return ahead switch
        {
            0 => "Today",
            1 => "Tomorrow",
            > 1 and < 7 => d.DayOfWeek.ToString(),
            _ => TimeFormats.DayShort(d.ToDateTime(TimeOnly.MinValue), today.ToDateTime(TimeOnly.MinValue)),
        };
    }

    /// <summary>The band in Foreword's words, with "before" a time when the message gave one.</summary>
    public static string WhenWords(WorkBand? band, TimeOnly? at)
    {
        var words = band switch
        {
            WorkBand.Morning => "In the morning",
            WorkBand.Day => "During the day",
            WorkBand.Evening => "In the evening",
            _ => null,
        };
        return (words, at) switch
        {
            (null, null) => "Whenever it fits",
            (null, { } t) => "Before " + Clock(t),
            ({ } w, null) => w,
            ({ } w, { } t) => $"{w}, before {Clock(t)}",
        };
    }

    public static string BandWords(WorkBand band) => WhenWords(band, null);

    public static string MinutesWords(int? minutes) =>
        minutes is { } m ? m.ToString(CultureInfo.InvariantCulture) : "Foreword guesses";

    /// <summary>The days a Change offers: today and the six after it, then no day.</summary>
    public static IReadOnlyList<DateOnly?> DaysOnOffer(DateOnly today) =>
        [.. Enumerable.Range(0, 7).Select(i => (DateOnly?)today.AddDays(i)), null];

    /// <summary>A typed time: "7pm", "7:30 PM", "09:15", "noon". Null when it won't read.</summary>
    public static TimeOnly? ParseTime(string typed)
    {
        var text = typed.Trim().ToLowerInvariant().Replace(".", string.Empty);
        if (text == "noon")
        {
            return new TimeOnly(12, 0);
        }
        if (text == "midnight")
        {
            return new TimeOnly(0, 0);
        }

        var match = TimePattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var hour = int.Parse(match.Groups["h"].Value, CultureInfo.InvariantCulture);
        var minute = match.Groups["m"].Success ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
        var half = match.Groups["ap"].Value;
        if (half.Length > 0)
        {
            if (hour is < 1 or > 12)
            {
                return null;
            }
            hour = half == "am" ? hour % 12 : hour % 12 + 12;
        }

        return hour is >= 0 and < 24 && minute is >= 0 and < 60 ? new TimeOnly(hour, minute) : null;
    }

    /// <summary>The event to write, or null when there is no day to put it on.</summary>
    public static ProposedEvent? AsEvent(WorkReading reading) =>
        reading.Kind == WorkKind.Event && reading.Day is { } day ? new ProposedEvent(reading.Title, day, reading.At) : null;

    /// <summary>A task or chore as it crosses to Foreword. An event is the calendar's, never Foreword's lists.</summary>
    public static MessageWorkPayload Payload(WorkReading reading, string sourceId)
    {
        if (reading.Kind == WorkKind.Event)
        {
            throw new ArgumentException("An event goes to the calendar, not to Foreword's lists.", nameof(reading));
        }

        var kind = reading.Kind == WorkKind.Chore ? "chore" : "task"; // not copy: wire words
        var band = reading.Band switch
        {
            WorkBand.Morning => "morning", // not copy: wire words
            WorkBand.Day => "day", // not copy: wire words
            WorkBand.Evening => "evening", // not copy: wire words
            _ => null,
        };
        var id = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"work:{kind}:{sourceId}")))[..16]; // not copy: a digest's salt
        return new MessageWorkPayload(id, kind, reading.Title,
            reading.Day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), band, reading.Minutes);
    }

    private static string Clock(TimeOnly time) => TimeFormats.Clock12(new DateTime(2000, 1, 1, time.Hour, time.Minute, 0));

    private static string FirstLine(string words)
    {
        var line = words.Trim().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrEmpty(line) ? "From a message" : line;
    }

    private static string Cut(string text)
    {
        if (text.Length <= MostTitle)
        {
            return text;
        }

        var room = text[..(MostTitle - 1)];
        var space = room.LastIndexOf(' ');
        return (space > MostTitle / 2 ? room[..space] : room).TrimEnd(' ', ',', ';', ':') + "…";
    }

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

    [GeneratedRegex(@"^(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ap>am|pm)?$")]
    private static partial Regex TimePattern();
}
