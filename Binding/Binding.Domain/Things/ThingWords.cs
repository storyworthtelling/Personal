using Storyworthtelling.Things;
using Storyworthtelling.Time;

namespace Binding.Domain.Things;

/// <summary>One part of the Things page: its heading and the things under it.</summary>
public sealed record ThingSection(string Title, IReadOnlyList<ThingEntry> Entries);

/// <summary>What the Things page says (the approved screen 4): the worst first, and each thing in one line.</summary>
public static class ThingWords
{
    private static readonly (ThingHealth Health, string Title)[] Order =
    [
        (ThingHealth.NotAnswering, "Not answering"),
        (ThingHealth.Slow, "Slow this week"),
        (ThingHealth.Steady, "Quick and steady"),
        (ThingHealth.Unknown, "Not asked yet"),
    ];

    public static string Kind(ThingKind kind) => kind switch
    {
        ThingKind.Light => "Light",
        ThingKind.Plug => "Plug",
        ThingKind.Switch => "Switch",
        ThingKind.Speaker => "Speaker",
        ThingKind.Display => "Display",
        ThingKind.Television => "Television",
        ThingKind.Thermostat => "Thermostat",
        ThingKind.SmokeAlarm => "Smoke alarm",
        ThingKind.Doorbell => "Doorbell",
        ThingKind.Washer => "Washer",
        ThingKind.Dryer => "Dryer",
        ThingKind.Oven => "Oven",
        ThingKind.Bed => "Bed",
        _ => "Thing",
    };

    public static IReadOnlyList<ThingSection> Sections(ThingBook book, DateTimeOffset now) =>
        Order.Select(part => new ThingSection(
                part.Title,
                book.Entries.Where(entry => entry.Health(now) == part.Health)
                    .OrderBy(entry => entry.Thing.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .Where(section => section.Entries.Count > 0)
            .ToList();

    /// <summary>"29 things, 1 not answering", under the page's heading and beside the Settings group.</summary>
    public static string Count(ThingBook book, DateTimeOffset now)
    {
        if (book.Entries.Count == 0)
        {
            return "None yet";
        }

        var silent = book.Entries.Count(entry => entry.Health(now) == ThingHealth.NotAnswering);
        return Quantities.Count(book.Entries.Count, "thing") + (silent > 0 ? $", {Quantities.Number(silent)} not answering" : string.Empty);
    }

    public static string Line(ThingEntry entry, DateTimeOffset now, TimeZoneInfo zone)
    {
        var asks = entry.Record.Asks;
        var missed = asks.Count(ask => ask.Outcome != ThingOutcome.Answered);
        return entry.Health(now) switch
        {
            ThingHealth.Unknown => "Found, and not asked anything yet",
            ThingHealth.NotAnswering when asks[^1].Outcome == ThingOutcome.Refused => "It answers, but won’t let Binding in",
            ThingHealth.NotAnswering => Since(entry, now, zone) + Misses(missed, always: false),
            _ => Speed(asks) + Misses(missed, always: true),
        };
    }

    /// <summary>"Silent since 6:12 pm", from the first ask of the run nothing answered.</summary>
    public static string Since(ThingEntry entry, DateTimeOffset now, TimeZoneInfo zone) =>
        SilentFrom(entry) is { } from
            ? "Silent since " + Moment(from, now, zone) + "."
            : "Silent.";

    private static DateTimeOffset? SilentFrom(ThingEntry entry)
    {
        DateTimeOffset? from = null;
        foreach (var ask in entry.Record.Asks.Reverse())
        {
            if (ask.Outcome == ThingOutcome.Answered)
            {
                break;
            }

            from = ask.At;
        }

        return from;
    }

    internal static string Moment(DateTimeOffset at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var (then, today) = (TimeZoneInfo.ConvertTime(at, zone), TimeZoneInfo.ConvertTime(now, zone));
        return then.Date == today.Date
            ? TimeFormats.Clock12(at, zone)
            : $"{TimeFormats.DayShort(then.DateTime, today.DateTime)}, {TimeFormats.Clock12(at, zone)}";
    }

    // The middle answer, since one slow evening shouldn't be what a light is known for.
    private static string Speed(IReadOnlyList<ThingAsk> asks)
    {
        var times = asks.Where(ask => ask.Outcome == ThingOutcome.Answered).Select(ask => ask.Milliseconds).Order().ToList();
        if (times.Count == 0)
        {
            return "No answers.";
        }

        return times[times.Count / 2] switch
        {
            < 500 => "Under half a second.",
            <= 1000 => "Under a second.",
            var middle => $"About {Quantities.Count((int)Math.Round(middle / 1000.0, MidpointRounding.AwayFromZero), "second")}.",
        };
    }

    private static string Misses(int missed, bool always) =>
        missed > 0 ? $" Missed {Quantities.Times(missed)} this week." : always ? " Never missed." : string.Empty;
}
