using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foreword.Domain.ComingUp;

/// <summary>One line of the page's Coming up list. <see cref="Key"/> is empty on the last line, when it counts the rest.</summary>
public sealed record ComingUpLine(string Key, string Day, string Text);

/// <summary>What the phone remembers of one occasion: when it was first heard of and the morning it was said ahead.</summary>
public sealed record HeardOf(DateOnly On, DateOnly Heard, DateOnly? Said = null);

/// <summary>A gift task already made, so one deleted or checked off is never made again.</summary>
public sealed record GiftMade(string Source, string TaskId, string? Person, DateOnly On);

/// <summary>A task already made of something Post found asked for, so one deleted or checked off is never made again.</summary>
public sealed record AskMade(string Id, DateOnly On);

/// <summary>
/// What is coming up and what has been said of it, on this phone. A thing is said once a week ahead and again on the day;
/// one heard of later than that is said the next morning, marked just added (the owner's approved board 4).
/// </summary>
public sealed record ComingUpBook
{
    public const int WeekAhead = 7;

    private const int KeepDays = 60;

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    /// <summary>The first morning this ran: what was already on the calendar then was not just added.</summary>
    public DateOnly? Began { get; init; }

    public IReadOnlyList<Occasion> Found { get; init; } = [];

    public IReadOnlyDictionary<string, HeardOf> Known { get; init; } = new Dictionary<string, HeardOf>();

    public IReadOnlyList<GiftMade> Gifts { get; init; } = [];

    public IReadOnlyList<AskMade> Asks { get; init; } = [];

    /// <summary>What Claude said of each title asked about: whether it is a school event.</summary>
    public IReadOnlyDictionary<string, bool> Judged { get; init; } = new Dictionary<string, bool>();

    public static ComingUpBook Empty { get; } = new();

    /// <summary>Takes a morning's look, noting anything new as heard of today.</summary>
    public ComingUpBook Heard(IReadOnlyList<Occasion> found, DateOnly today)
    {
        var known = Known.Where(pair => pair.Value.On >= today.AddDays(-KeepDays)).ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var occasion in found)
        {
            known.TryAdd(occasion.Key, new HeardOf(occasion.On, today));
        }

        return this with
        {
            Began = Began ?? today,
            Found = found,
            Known = known,
            Gifts = [.. Gifts.Where(gift => gift.On >= today.AddDays(-KeepDays))],
            Asks = [.. Asks.Where(ask => ask.On >= today.AddDays(-KeepDays))],
        };
    }

    /// <summary>
    /// This morning's lines, at most <paramref name="most"/>. When more fall together than fit, the household's are kept and
    /// the last line counts the rest, which are said the next morning instead.
    /// </summary>
    public IReadOnlyList<ComingUpLine> Lines(DateOnly today, int most)
    {
        var due = Found.Where(occasion => occasion.Printed && IsDue(occasion, today)).ToList();
        var kept = due.Count <= most
            ? due
            : [.. due.OrderBy(occasion => occasion.Household ? 0 : 1).ThenBy(occasion => occasion.On).Take(Math.Max(most - 1, 0))];

        var lines = kept
            .OrderBy(occasion => occasion.On == today ? 0 : 1)
            .ThenBy(occasion => JustAdded(occasion, today) ? 1 : 0)
            .ThenBy(occasion => occasion.On)
            .ThenBy(occasion => occasion.Household ? 0 : 1)
            .Select(occasion => new ComingUpLine(occasion.Key, Day(occasion.On, today), JustAdded(occasion, today) ? occasion.Title + " · just added" : occasion.Title))
            .ToList();
        if (kept.Count < due.Count)
        {
            lines.Add(new ComingUpLine(string.Empty, string.Empty, $"And {due.Count - kept.Count} more"));
        }

        return lines;
    }

    /// <summary>Notes what a page said, once it is on the tablet.</summary>
    public ComingUpBook Said(IEnumerable<ComingUpLine> lines, DateOnly today)
    {
        var known = Known.ToDictionary(pair => pair.Key, pair => pair.Value);
        foreach (var line in lines)
        {
            if (known.TryGetValue(line.Key, out var heard))
            {
                known[line.Key] = heard with { Said = heard.Said ?? today };
            }
        }

        return this with { Known = known };
    }

    public ComingUpBook WithJudged(IReadOnlyDictionary<string, bool> answers, IReadOnlyCollection<string> stillThere) => this with
    {
        // Only titles still on the calendar are remembered, so the list never grows.
        Judged = Judged.Where(pair => stillThere.Contains(pair.Key)).Concat(answers.Where(pair => !Judged.ContainsKey(pair.Key)))
            .ToDictionary(pair => pair.Key, pair => pair.Value),
    };

    private bool IsDue(Occasion occasion, DateOnly today)
    {
        if (occasion.On == today)
        {
            return true;
        }

        return occasion.On > today && occasion.On <= today.AddDays(WeekAhead)
            && (!Known.TryGetValue(occasion.Key, out var heard) || heard.Said is null || heard.Said == today);
    }

    private bool JustAdded(Occasion occasion, DateOnly today) =>
        occasion.On != today
        && Known.TryGetValue(occasion.Key, out var heard)
        && heard.Heard > Began
        && heard.Heard.AddDays(WeekAhead) > heard.On;

    // not copy: a date format
    private static string Day(DateOnly on, DateOnly today) => on == today ? "Today" : on.ToString("ddd d", CultureInfo.InvariantCulture);

    public string Write() => JsonSerializer.Serialize(this, Json);

    /// <summary>The book, or an empty one for nothing or something unreadable: the worst a lost book does is say a thing twice.</summary>
    public static ComingUpBook Read(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<ComingUpBook>(stored, Json) ?? Empty;
        }
        catch (JsonException)
        {
            return Empty;
        }
    }
}
