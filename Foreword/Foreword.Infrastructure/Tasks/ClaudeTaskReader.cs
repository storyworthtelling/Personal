using Storyworthtelling.Voice.Claude;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foreword.Domain.Health;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Handwriting;
using Storyworthtelling.Voice.Health;

namespace Foreword.Infrastructure.Tasks;

/// <summary>
/// Reads the owner's own sentence into a structured rule (T6 → T4).
///
/// <para>Every failure here is quiet and returns nothing. The caller keeps the sentence anyway as an
/// unparsed once task and reads it again on the next run that reaches Claude — so a rule typed on a
/// dead network becomes a rule without anyone retyping it, and a model that will not answer costs
/// the rule's structure rather than the rule.</para>
/// </summary>
public class ClaudeTaskReader(
    HttpClient httpClient,
    IOptions<AnthropicOptions> options,
    ILogger<ClaudeTaskReader> logger,
    ICredentialHealthSink? healthSink = null,
    Func<DateOnly>? today = null) : ITaskReadingClient
{
    private const string Instruction =
        "You turn one sentence from a personal planner into a structured task rule. Respond with " +
        "ONLY a JSON object and no prose. Fields: " +
        "{\"title\": string (short, imperative, no scheduling words — \"Mow the lawn\", not " +
        "\"Mow the lawn on Saturday\"), " +
        "\"kind\": \"rule\" (repeats on a fixed schedule) | \"smart\" (places itself in a window by " +
        "conditions) | \"once\" (happens once), " +
        "\"repeat\": \"daily\" | \"weekly\" | \"monthly\" | \"yearly\" (rule only), " +
        "\"every\": a whole number, how many of those apart (2 for every other week), default 1, " +
        "\"on\": an array of day names (a weekly rule only; [\"Tuesday\", \"Thursday\"] for both), " +
        "\"start\": the ISO date it first falls on, or null — for a monthly or yearly rule a date that " +
        "shows the day meant (for \"the last Friday\", a last Friday), " +
        "\"monthlyBy\": \"date\" | \"weekday\" | \"lastDay\" (monthly or yearly only: the same date, the " +
        "same weekday counted as the start is, or the month's last day), " +
        "\"fromDone\": true when it counts from when it was last done (\"three months after I change it\") " +
        "rather than the calendar, " +
        "\"window\": \"anyDay\" | \"weekend\" | \"weekdays\" (smart only), " +
        "\"prefers\": a day name or null (smart only), " +
        "\"dryHoursNeeded\": integer or null — consecutive hours without rain the task needs; null " +
        "when the weather is irrelevant to it, " +
        "\"seasonFrom\" / \"seasonTo\": month numbers 1-12, or null for all year (a season may wrap " +
        "the new year, e.g. 11 to 2), " +
        "\"ifNoDay\": \"printAnyway\" | \"skipTheWeek\" — what to do when no day in the window " +
        "qualifies; prefer printAnyway unless the sentence says the task genuinely cannot be done, " +
        "\"due\": an ISO date or null (once only), " +
        "\"minutes\": a whole number, how long it usually takes, or null when you cannot tell, " +
        "\"needsHome\": true when it can only be done at home (\"water the ferns\", \"bins out\"), false when it " +
        "can be done anywhere (\"vitamins\", \"read for 20 minutes\", \"call Mom\"), " +
        "\"when\": \"morning\" (before the owner's work starts) | \"day\" | \"evening\" (after the " +
        "children's bedtime), or null when the sentence gives no hint. Use the times in the context " +
        "line when there is one. Never guess from the kind of chore alone. " +
        "Choose \"smart\" only when the sentence gives a window AND a condition. A sentence with a " +
        "plain schedule is a \"rule\"; one with neither is \"once\".";

    private readonly AnthropicOptions options = options.Value;
    private readonly Func<DateOnly> today = today ?? (() => DateOnly.FromDateTime(DateTime.Now));
    private readonly ClaudeMessagesClient claude = new(httpClient, () => options.Value.ApiKey, healthSink);

    public async Task<ForewordTask?> Read(string sentence, DayShape? shape = null)
    {
        // Nothing to read, and asking a model to read nothing spends a call to be told so.
        if (string.IsNullOrWhiteSpace(sentence) || string.IsNullOrWhiteSpace(options.ApiKey))
        {
            return null;
        }

        try
        {
            var reply = await claude.SendAsync(
                ClaudeRequest.Plain(options.Model, 600, Instruction, WithContext(sentence, shape, today())), CancellationToken.None);
            return Parse(reply.Text, sentence, today());
        }
        catch (ClaudeRequestException ex)
        {
            logger.LogWarning("Task reading failed: {Failure} {Status}", ex.Failure, (int?)ex.StatusCode);
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Task reading failed for: {Sentence}", sentence);
            return null;
        }
    }

    /// <summary>
    /// The sentence, and under it what the model needs to place the task in the day. Only what is
    /// known: an unset edge is left out rather than filled with a guess.
    /// </summary>
    private static string WithContext(string sentence, DayShape? shape, DateOnly today)
    {
        var facts = new List<string> { $"today is {today:yyyy-MM-dd} ({today.DayOfWeek})" };

        if (shape?.WorkStart is { } start)
        {
            facts.Add($"the owner's work starts at {start:HH\\:mm}");
        }

        if (shape?.Bedtime is { } bedtime)
        {
            facts.Add($"the children's bedtime is {bedtime:HH\\:mm}");
        }

        return $"{sentence}\n\nContext: {string.Join(" and ", facts)}.";
    }

    private static ForewordTask? Parse(string text, string sentence, DateOnly today)
    {
        if (Object(text) is not { } rule)
        {
            return null;
        }

        var title = String(rule, "title");
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var kind = String(rule, "kind").ToLowerInvariant() switch
        {
            "rule" => TaskKind.Rule,
            "smart" => TaskKind.Smart,
            _ => TaskKind.Once,
        };

        bool? needsHome = rule.TryGetProperty("needsHome", out var home) && home.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? home.GetBoolean()
            : null;

        return new ForewordTask
        {
            Id = Guid.NewGuid().ToString("n"),
            Title = title,
            Kind = kind,
            Repeat = String(rule, "repeat").ToLowerInvariant() switch
            {
                "weekly" => Repeat.Weekly,
                "monthly" => Repeat.Monthly,
                "yearly" => Repeat.Yearly,
                _ => Repeat.Daily,
            },
            Every = Int(rule, "every") is >= 1 and <= 365 and var every ? every : 1,
            Days = Days(rule),
            On = Day(String(rule, "on")),
            Starts = kind == TaskKind.Rule ? Date(String(rule, "start")) ?? today : null,
            MonthlyBy = String(rule, "monthlyBy").ToLowerInvariant() switch
            {
                "weekday" => MonthlyBy.Weekday,
                "lastday" => MonthlyBy.LastDay,
                _ => MonthlyBy.Date,
            },
            FromDone = rule.TryGetProperty("fromDone", out var fromDone) && fromDone.ValueKind == JsonValueKind.True,
            Window = String(rule, "window").ToLowerInvariant() switch
            {
                "weekend" => TaskWindow.Weekend,
                "weekdays" => TaskWindow.Weekdays,
                _ => TaskWindow.AnyDay,
            },
            Prefers = Day(String(rule, "prefers")),
            DryHoursNeeded = Int(rule, "dryHoursNeeded"),
            Season = Season(rule),
            IfNoDay = String(rule, "ifNoDay").ToLowerInvariant() == "skiptheweek"
                ? NoDayFallback.SkipTheWeek
                : NoDayFallback.PrintAnyway,
            Due = Date(String(rule, "due")),
            When = When(String(rule, "when")),
            Minutes = Minutes(Int(rule, "minutes")),
            NeedsHome = needsHome,
            NeedsHomeGuessed = needsHome is not null,

            // Kept whatever happens, so the rule can be read again later and so the edit screen can
            // offer "retype it in your own words" against what they actually wrote.
            Written = sentence,
        };
    }


    /// <summary>
    /// The JSON object inside the reply. Found rather than required: models wrap JSON in prose
    /// however firmly they are told not to, and a rule lost to a sentence of preamble is a rule the
    /// owner has to type twice.
    /// </summary>
    private static JsonElement? Object(string text)
    {
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            return null;
        }

        try
        {
            return JsonDocument.Parse(text[start..(end + 1)]).RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static int? Minutes(int? said) => said is > 0 ? TaskMinutes.Clamp(said.Value) : null;

    private static TaskBand? When(string word) => word.ToLowerInvariant() switch
    {
        "morning" => TaskBand.Morning,
        "day" => TaskBand.DuringTheDay,
        "evening" => TaskBand.Evening,
        _ => null,
    };

    private static SeasonRange Season(JsonElement rule) =>
        Int(rule, "seasonFrom") is { } from && Int(rule, "seasonTo") is { } to
        && from is >= 1 and <= 12 && to is >= 1 and <= 12
            ? new SeasonRange(from, to)
            : SeasonRange.AllYear;

    private static string String(JsonElement rule, string name) =>
        rule.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;

    private static int? Int(JsonElement rule, string name) =>
        rule.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetInt32()
            : null;

    /// <summary>The weekly rule's days: an array of names, or one name as an older reply gave it.</summary>
    private static IReadOnlyList<DayOfWeek> Days(JsonElement rule)
    {
        if (!rule.TryGetProperty("on", out var on))
        {
            return [];
        }

        var names = on.ValueKind switch
        {
            JsonValueKind.Array => on.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString() ?? string.Empty),
            JsonValueKind.String => [on.GetString() ?? string.Empty],
            _ => [],
        };

        return [.. names.Select(Day).OfType<DayOfWeek>().Distinct()];
    }

    private static DayOfWeek? Day(string name) =>
        Enum.TryParse<DayOfWeek>(name, ignoreCase: true, out var day) ? day : null;

    private static DateOnly? Date(string value) =>
        DateOnly.TryParse(value, out var date) ? date : null;
}
