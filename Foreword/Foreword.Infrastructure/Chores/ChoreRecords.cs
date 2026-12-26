using System.Globalization;
using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Storyworthtelling.Household;

namespace Foreword.Infrastructure.Chores;

/// <summary>
/// How a chore and a cap are kept as record fields. The names are <b>frozen</b>: the file outlives
/// every build, and a field this build does not know is carried through untouched by an edit.
/// </summary>
internal static class ChoreRecords
{
    public const int SchemaVersion = 1;

    public const string ChoreKind = "chore";
    public const string CapsKind = "chore-caps";
    public const string BeatKind = "chore-beat";

    /// <summary>The one beat record: the owner's install saying it is alive. Last writer wins, which is the point.</summary>
    public static RecordKey OwnerBeatKey { get; } = new(BeatKind, "owner");

    public static Dictionary<string, string> BeatFields(DateTimeOffset at) => new(StringComparer.Ordinal)
    {
        ["at"] = at.ToString("o", CultureInfo.InvariantCulture),
    };

    public static DateTimeOffset? ReadBeat(HouseholdDocument document) =>
        document.Live(OwnerBeatKey) is { } record
        && record.Fields.TryGetValue("at", out var text)
        && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at)
            ? at
            : null;

    private const string DateFormat = "yyyy-MM-dd";

    public const string AwayKind = "chore-away";

    /// <summary>A person's days away, written by their own phone. Dates and nothing else.</summary>
    public static RecordKey AwayKeyOf(string personId) => new(AwayKind, personId);

    public static Dictionary<string, string> AwayFields(IReadOnlyList<AwayDays> days) => new(StringComparer.Ordinal)
    {
        ["days"] = string.Join(' ', days.Select(range => Date(range.From) + "/" + Date(range.Until))),
    };

    public static HouseholdAway ReadAway(HouseholdDocument document) => HouseholdAway.Of(
        document.LiveRecords
            .Where(record => record.Key.Kind == AwayKind)
            .Select(record => KeyValuePair.Create(record.Key.Id, Days(record.Fields))));

    /// <summary>The ranges that read. One that does not is left out, which is that person taken to be home.</summary>
    private static IReadOnlyList<AwayDays> Days(IReadOnlyDictionary<string, string> fields)
    {
        var days = new List<AwayDays>();
        foreach (var range in (Text(fields, "days") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (range.Split('/') is [var first, var last] && Day(first) is { } from && Day(last) is { } until && until >= from)
            {
                days.Add(new AwayDays(from, until));
            }
        }

        return days;
    }

    private static string Date(DateOnly day) => day.ToString(DateFormat, CultureInfo.InvariantCulture);

    private static DateOnly? Day(string? text) =>
        DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

    public static RecordKey KeyOf(string choreId) => new(ChoreKind, choreId);

    public static RecordKey CapsKeyOf(string personId) => new(CapsKind, personId);

    public static Dictionary<string, string> FieldsOf(SharedChore chore) => new(StringComparer.Ordinal)
    {
        ["task"] = CalendarMappingCodec.Write(chore.Task),
        ["parent"] = chore.ParentId ?? string.Empty,
        ["assignee"] = chore.AssigneeId ?? string.Empty,
        ["done-on"] = chore.DoneOn is { } done ? Date(done) : string.Empty,
        ["stand-in"] = chore.StandInId ?? string.Empty,
        ["stand-in-until"] = chore.StandInUntil is { } until ? Date(until) : string.Empty,
    };

    /// <summary>The chore a live record holds, or null when its task will not read (left alone, never replaced).</summary>
    public static SharedChore? ReadChore(HouseholdRecord record)
    {
        var fields = record.Fields;
        if (!fields.TryGetValue("task", out var json) || CalendarMappingCodec.Read<ForewordTask>(json) is not { } task)
        {
            return null;
        }

        return new SharedChore
        {
            Task = task,
            ParentId = Text(fields, "parent"),
            AssigneeId = Text(fields, "assignee"),
            DoneOn = Day(Text(fields, "done-on")),
            StandInId = Text(fields, "stand-in"),
            StandInUntil = Day(Text(fields, "stand-in-until")),
        };
    }

    public static string CapField(DayOfWeek day) => "d" + (int)day;

    public static ChoreCaps ReadCaps(HouseholdDocument document)
    {
        var caps = ChoreCaps.None;
        foreach (var record in document.LiveRecords.Where(record => record.Key.Kind == CapsKind))
        {
            foreach (var day in Enum.GetValues<DayOfWeek>())
            {
                if (record.Fields.TryGetValue(CapField(day), out var text)
                    && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var minutes))
                {
                    caps = caps.With(record.Key.Id, day, minutes);
                }
            }
        }

        return caps;
    }

    private static string? Text(IReadOnlyDictionary<string, string> fields, string name) =>
        fields.TryGetValue(name, out var value) && !string.IsNullOrWhiteSpace(value) ? value.Trim() : null;
}
