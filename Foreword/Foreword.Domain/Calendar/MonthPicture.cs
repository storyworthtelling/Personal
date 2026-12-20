using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Foreword.Domain.Models;

namespace Foreword.Domain.Calendar;

/// <summary>
/// What a month's picture is painted from: the titles of the month's entries, once each, cut short.
/// Foreword's own Task time blocks are not the month's life. The titles go only to Claude, which turns
/// them into a few plain subjects; no title, name, place or time reaches the painter.
/// </summary>
public static class MonthPictureFacts
{
    public const int MostEntries = 40;
    public const int LongestEntry = 80;

    public static IReadOnlyList<string> Titles(DateOnly today, IEnumerable<CalendarEvent> events)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var titles = new List<string>();

        foreach (var calendarEvent in events)
        {
            var day = DateOnly.FromDateTime(calendarEvent.Start);
            var title = calendarEvent.Title.Trim();
            if (calendarEvent.TaskTimeKey is not null || title.Length == 0 || day > last || DateOnly.FromDateTime(calendarEvent.End) < first)
            {
                continue;
            }

            if (title.Length > LongestEntry)
            {
                title = title[..LongestEntry];
            }

            if (seen.Add(title))
            {
                titles.Add(title);
            }

            if (titles.Count == MostEntries)
            {
                break;
            }
        }

        return titles;
    }
}

/// <summary>Claude's half: the month's entries in, a few plain subjects out.</summary>
public static partial class MonthSubjects
{
    public const int MostSubjects = 4;
    public const int LongestSubject = 6;

    public const string Instruction =
        "You choose what a wall calendar's picture for one month should show. You are given the month " + // not copy: a model prompt
        "and the entries on a household's calendar. Name up to four plain things to paint that capture " + // not copy: a model prompt
        "the month's events, activities and holidays, and the season. Each is a few words, like " + // not copy: a model prompt
        "\"a piano recital\", \"Christmas\", \"the first snow\" or \"a soccer game\". Never a person's name, " + // not copy: a model prompt
        "a place's name, a time, a number or anything private; a doctor's or other appointment becomes " + // not copy: a model prompt
        "nothing. Prefer what is happy and visible. Respond with ONLY a JSON object: {\"subjects\": [string]}.";

    public static string Ask(DateOnly today, IReadOnlyList<string> titles) =>
        "The month: " + new DateOnly(today.Year, today.Month, 1).ToString("MMMM", CultureInfo.InvariantCulture) + ".\n" +
        "The calendar's entries:\n" + string.Join("\n", titles.Select(title => "- " + title)); // not copy: a model prompt

    /// <summary>The subjects, or none when the reply will not read. A subject with a digit, or longer than a few words, is dropped.</summary>
    public static IReadOnlyList<string> Parse(string reply)
    {
        var start = reply.IndexOf('{');
        var end = reply.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(reply[start..(end + 1)]);
            if (!document.RootElement.TryGetProperty("subjects", out var subjects) || subjects.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return subjects.EnumerateArray()
                .Where(subject => subject.ValueKind == JsonValueKind.String)
                .Select(subject => subject.GetString()!.Trim())
                .Where(subject => subject.Length > 0 && !Digit().IsMatch(subject) && subject.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= LongestSubject)
                .Take(MostSubjects)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    [GeneratedRegex(@"\d")]
    private static partial Regex Digit();
}

/// <summary>The painter's prompt: the approved linocut, the month's subjects and its season.</summary>
public static class MonthPicturePrompt
{
    public static string For(DateOnly today, IReadOnlyList<string> subjects)
    {
        var season = Seasons.Of(today.Month).ToString().ToLowerInvariant();
        var prompt =
            "A linocut-style print in two inks, terracotta and deep ink grey, on cream paper, bold carved " +
            "lines and simple shapes, drawn by hand in graphite and coloured pencil with visible paper " + // not copy: a model prompt
            "tooth, in the manner of a wall-calendar picture. Fill the frame edge to edge with the print, " + // not copy: a model prompt
            "no border, no frame, no people's faces, no text, no letters, no numbers. " + // not copy: a model prompt
            $"It is {season}."; // not copy: a model prompt
        return subjects.Count == 0
            ? prompt + $" Show the {season} itself: its weather, plants and creatures." // not copy: a model prompt
            : prompt + " The subjects, together in one scene: " + string.Join(", ", subjects) + "."; // not copy: a model prompt
    }
}

/// <summary>When a month is painted, and where its picture is kept.</summary>
public static class MonthPictureSchedule
{
    /// <summary>How long a try waits before the next, so a refusal is not asked again every time Today opens.</summary>
    public static readonly TimeSpan BetweenTries = TimeSpan.FromHours(6);

    public static string Month(DateOnly today) => today.ToString("yyyy-MM", CultureInfo.InvariantCulture); // not copy: a stored value

    public static string FileName(DateOnly today) => "month-" + Month(today) + ".webp"; // not copy: a file name

    public static bool Due(DateOnly today, string? paintedMonth, DateTimeOffset? lastTry, DateTimeOffset now) =>
        paintedMonth != Month(today) && (lastTry is null || now - lastTry.Value >= BetweenTries);
}

/// <summary>One line a try: the outcome and counts, never a subject or an entry.</summary>
public static class MonthPictureLog
{
    public const string Restored = "MONTH PICTURE restored from Drive";

    public static string Painted(int subjects) =>
        subjects == 0 ? "MONTH PICTURE painted from the season alone" : $"MONTH PICTURE painted from {subjects} subjects";

    public static string NotPainted(string why) => "MONTH PICTURE not painted: " + why;
}

/// <summary>What the painter gave back: the picture's bytes, or why there is none.</summary>
public sealed record MonthPainting(byte[]? Picture, string Why)
{
    public static MonthPainting Of(byte[] picture) => new(picture, string.Empty);

    public static MonthPainting Refused(string why) => new(null, why);
}

/// <summary>How a month's try went: painted (or restored), or why not.</summary>
public sealed record MonthPictureOutcome(bool Painted, string Why);
