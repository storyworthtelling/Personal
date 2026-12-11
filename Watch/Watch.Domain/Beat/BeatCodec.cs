using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Watch.Domain.Updates;

namespace Watch.Domain.Beat;

/// <summary>
/// Beat's message codec (plan §2.5, P14 D1): UTF-8 JSON with an integer <c>v</c> and a <c>kind</c>, one shape per contract,
/// read for the path it arrived on, as strict as Wave's: each kind carries exactly its own fields, once each, so nothing rides
/// beside today's session or a recorded one by any name (a birthdate above all, A24). A newer <c>v</c> is refused before
/// anything else is read; a missing, mistyped, duplicated, unknown, over-long or out-of-range field, a series out of order,
/// or a message over <see cref="BeatLimits.MaxBytes"/>, refuses the whole message. A series point is a pair of whole numbers,
/// seconds into the session and the reading, so the fullest session fits one message.
/// </summary>
public static class BeatCodec
{
    /// <summary>
    /// The version both ends write and read. Chunk E2 put the dinner hour on <c>beat/today</c> at v2, which a release-D watch refused
    /// as newer, losing the whole workout; the release E fix round gave the dinner hour its own path instead, so every message is v1.
    /// </summary>
    public const int Version = 1;

    // Wire words, frozen: the envelope and the kinds.
    public const string VersionField = "v";
    public const string KindField = "kind";
    public const string AskKind = "ask";
    public const string TodayKind = "today";
    public const string SessionKind = "session";
    public const string KeptKind = "kept";

    // Wire words, frozen: the fields.
    public const string DayField = "day";
    public const string WorkoutField = "workout";
    public const string ChangeField = "change";
    public const string FromField = "from";
    public const string IdField = "id";
    public const string SportField = "sport";
    public const string LengthField = "length";
    public const string ZoneField = "zone";
    public const string FloorsField = "floors";
    public const string MaximumField = "maximum";
    public const string ExercisesField = "exercises";
    public const string NameField = "name";
    public const string SetsField = "sets";
    public const string RepsField = "reps";
    public const string RestField = "rest";
    public const string TempoLowField = "tempoLow";
    public const string TempoHighField = "tempoHigh";
    public const string StartField = "start";
    public const string EndField = "end";
    public const string EndedField = "ended";
    public const string HeartField = "heart";
    public const string CadenceField = "cadence";
    public const string MetresField = "metres";
    public const string ExerciseField = "exercise";
    public const string SetField = "set";
    public const string AtField = "at";
    public const string EaseOffsField = "easeOffs";
    public const string WhyField = "why";
    public const string DinnerKind = "dinner";
    public const string AwayField = "away";

    // Wire words, frozen, in each enum's order.
    private static readonly string[] KindWords = ["strength", "run", "walk", "treadmill", "cycle", "row", "mobility"];
    private static readonly string[] ChangeWords = ["none", "swapped", "skipped"];
    private static readonly string[] EndWords = ["done", "stopped"];
    private static readonly string[] WhyWords = ["above-maximum", "not-recovering"];
    private static readonly string[] PresenceWords = ["home", "away", "unknown"];

    // Each kind's whole set of fields: the envelope's, then its own. A field not named here refuses the message.
    private static readonly string[] Envelope = [VersionField, KindField];
    private static readonly string[] WorkoutFields = [IdField, SportField, LengthField, ZoneField, FloorsField, MaximumField, ExercisesField];
    private static readonly string[] ExerciseFields = [NameField, SetsField, RepsField, LengthField, RestField, TempoLowField, TempoHighField];
    private static readonly string[] SessionFields = [IdField, WorkoutField, StartField, EndField, EndedField, HeartField, CadenceField, MetresField, SetsField, EaseOffsField];
    private static readonly string[] SetFields = [ExerciseField, SetField, RepsField, AtField];
    private static readonly string[] EaseOffFields = [AtField, WhyField];
    private static readonly string[] DinnerFields = [AtField, LengthField, AwayField];
    private static readonly string[] UnreadFields = [AwayField];

    private const long MinutesInADay = 24 * 60;

    private const string DayFormat = "yyyy-MM-dd";

    // The latest instant a DateTimeOffset holds, in Unix milliseconds.
    private const long LastInstant = 253_402_300_799_999;

    // An exercise's name is written as itself, not as \uXXXX, so a session keeps to its budget. This is JSON between two of
    // the suite's own apps, never HTML, which is the only place the relaxed escaping is unsafe.
    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly long LongestSession = (long)BeatLimits.Session.TotalMilliseconds;

    private static readonly long LongestRest = (long)BeatLimits.Rest.TotalMilliseconds;

    public static byte[] Encode(BeatMessage message)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, Version);
            switch (message)
            {
                case TodayAsk:
                    writer.WriteString(KindField, AskKind);
                    break;
                case BeatToday today:
                    writer.WriteString(KindField, TodayKind);
                    writer.WriteString(DayField, today.Day.ToString(DayFormat, CultureInfo.InvariantCulture));
                    writer.WriteString(ChangeField, Word(today.Change.What));
                    if (today.Change.From is { } from)
                    {
                        writer.WriteString(FromField, Word(from));
                    }
                    if (today.Workout is { } workout)
                    {
                        writer.WritePropertyName(WorkoutField);
                        writer.WriteStartObject();
                        WriteWorkout(writer, workout);
                        writer.WriteEndObject();
                    }
                    break;
                case DinnerAsk:
                    writer.WriteString(KindField, AskKind);
                    break;
                case DinnerTonight tonight:
                    writer.WriteString(KindField, DinnerKind);
                    if (tonight.Dinner is { } dinner)
                    {
                        // The hour as minutes after midnight and its length in minutes: whole minutes, as the household gave them.
                        writer.WriteNumber(AtField, (long)dinner.At.ToTimeSpan().TotalMinutes);
                        writer.WriteNumber(LengthField, (long)dinner.Length.TotalMinutes);
                        writer.WriteString(AwayField, Word(dinner.Away));
                    }
                    else if (tonight.Unread)
                    {
                        writer.WriteString(AwayField, Word(DinnerPresence.Unknown));
                    }
                    break;
                case BeatSession session:
                    writer.WriteString(KindField, SessionKind);
                    WriteSession(writer, session);
                    break;
                case SessionKept kept:
                    writer.WriteString(KindField, KeptKind);
                    writer.WriteString(IdField, kept.Id);
                    break;
                default:
                    throw new ArgumentException($"{message.GetType().Name} is not a Beat message.", nameof(message));
            }
            writer.WriteEndObject();
        }
        return json.ToArray();
    }

    /// <summary>The message that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<BeatMessage> Decode(string? path, byte[]? bytes)
    {
        if (path is null || !WatchIdentity.BeatPaths.Contains(path, StringComparer.Ordinal)
            || bytes is null || bytes.Length == 0 || bytes.Length > BeatLimits.MaxBytes)
        {
            return ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, 0);
            }

            var version = ContractVersion.Of(root, VersionField);
            if (version <= 0)
            {
                return ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, 0);
            }
            if (version > Version)
            {
                return ContractRead<BeatMessage>.Refused(ContractRefusal.Newer, version);
            }

            var kind = root.TryGetProperty(KindField, out var said) && said.ValueKind == JsonValueKind.String ? said.GetString() : null;
            var message = Read(path, kind, root);
            return message is null
                ? ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, version)
                : ContractRead<BeatMessage>.Read(message, version);
        }
        catch (JsonException)
        {
            // Not JSON: nothing in it can be trusted, so it is refused as unreadable, and the line says so.
            return ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
    }

    public static string Word(BeatKind kind) => KindWords[(int)kind];

    public static string Word(ChangeKind change) => ChangeWords[(int)change];

    public static string Word(SessionEnd ended) => EndWords[(int)ended];

    public static string Word(EaseOffReason why) => WhyWords[(int)why];

    public static string Word(DinnerPresence presence) => PresenceWords[(int)presence];

    // ---- writing ----

    private static void WriteWorkout(Utf8JsonWriter writer, BeatWorkout workout)
    {
        writer.WriteString(IdField, workout.Id);
        writer.WriteString(SportField, Word(workout.Kind));
        writer.WriteNumber(LengthField, Milliseconds(workout.Length));
        writer.WriteNumber(ZoneField, workout.Zone);
        if (workout.Limits is { } limits)
        {
            writer.WritePropertyName(FloorsField);
            writer.WriteStartArray();
            foreach (var floor in limits.Floors)
            {
                writer.WriteNumberValue(floor);
            }
            writer.WriteEndArray();
            writer.WriteNumber(MaximumField, limits.Maximum);
        }
        writer.WritePropertyName(ExercisesField);
        writer.WriteStartArray();
        foreach (var exercise in workout.Exercises)
        {
            writer.WriteStartObject();
            writer.WriteString(NameField, exercise.Name);
            writer.WriteNumber(SetsField, exercise.Sets);
            writer.WriteNumber(RepsField, exercise.Reps);
            writer.WriteNumber(LengthField, Milliseconds(exercise.Length));
            writer.WriteNumber(RestField, Milliseconds(exercise.Rest));
            writer.WriteNumber(TempoLowField, exercise.TempoLow);
            writer.WriteNumber(TempoHighField, exercise.TempoHigh);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteSession(Utf8JsonWriter writer, BeatSession session)
    {
        writer.WriteString(IdField, session.Id);
        writer.WriteString(WorkoutField, session.Workout);
        writer.WriteNumber(StartField, session.Start.ToUnixTimeMilliseconds());
        writer.WriteNumber(EndField, session.End.ToUnixTimeMilliseconds());
        writer.WriteString(EndedField, Word(session.Ended));
        WriteSeries(writer, HeartField, session.Heart.Select(point => (point.At, point.Bpm)));
        WriteSeries(writer, CadenceField, session.Cadence.Select(point => (point.At, point.PerMinute)));
        writer.WriteNumber(MetresField, session.Metres);
        writer.WritePropertyName(SetsField);
        writer.WriteStartArray();
        foreach (var set in session.Sets)
        {
            writer.WriteStartObject();
            writer.WriteNumber(ExerciseField, set.Exercise);
            writer.WriteNumber(SetField, set.Set);
            writer.WriteNumber(RepsField, set.Reps);
            writer.WriteNumber(AtField, Seconds(set.At));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WritePropertyName(EaseOffsField);
        writer.WriteStartArray();
        foreach (var mark in session.EaseOffs)
        {
            writer.WriteStartObject();
            writer.WriteNumber(AtField, Seconds(mark.At));
            writer.WriteString(WhyField, Word(mark.Why));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    // A series is pairs: seconds into the session, then the reading.
    private static void WriteSeries(Utf8JsonWriter writer, string field, IEnumerable<(TimeSpan At, int Value)> points)
    {
        writer.WritePropertyName(field);
        writer.WriteStartArray();
        foreach (var (at, value) in points)
        {
            writer.WriteStartArray();
            writer.WriteNumberValue(Seconds(at));
            writer.WriteNumberValue(value);
            writer.WriteEndArray();
        }
        writer.WriteEndArray();
    }

    private static long Milliseconds(TimeSpan span) => (long)span.TotalMilliseconds;

    private static long Seconds(TimeSpan span) => (long)span.TotalSeconds;

    // ---- reading ----

    private static BeatMessage? Read(string path, string? kind, JsonElement root) => (path, kind) switch
    {
        (WatchIdentity.BeatTodayPath, AskKind) => Exactly(root, []) ? new TodayAsk() : null,
        (WatchIdentity.BeatTodayPath, TodayKind) => ReadToday(root),
        (WatchIdentity.BeatDinnerPath, AskKind) => Exactly(root, []) ? new DinnerAsk() : null,
        (WatchIdentity.BeatDinnerPath, DinnerKind) => ReadDinner(root),
        (WatchIdentity.BeatSessionPath, SessionKind) => ReadSession(root),
        (WatchIdentity.BeatSessionPath, KeptKind) => Exactly(root, [IdField]) && Id(root, IdField, BeatIds.IsAct, out var id) ? new SessionKept(id) : null,
        _ => null,
    };

    // The day, the morning's change and what it changed from, and today's session when there is one. A swap has a session
    // of another kind; a skip and a rest day have none; only a change names what it changed from.
    private static BeatToday? ReadToday(JsonElement root)
    {
        var hasFrom = root.TryGetProperty(FromField, out var fromSaid) && fromSaid.ValueKind != JsonValueKind.Undefined;
        var hasWorkout = root.TryGetProperty(WorkoutField, out var said);
        string[] fields = [DayField, ChangeField, .. hasFrom ? new[] { FromField } : [], .. hasWorkout ? new[] { WorkoutField } : []];
        if (!Exactly(root, fields) || !Day(root, out var day) || !Pick(root, ChangeField, ChangeWords, out var picked))
        {
            return null;
        }

        var what = (ChangeKind)picked;
        BeatKind? from = null;
        if (hasFrom)
        {
            if (!Pick(root, FromField, KindWords, out var fromKind))
            {
                return null;
            }
            from = (BeatKind)fromKind;
        }

        BeatWorkout? workout = null;
        if (hasWorkout && (workout = ReadWorkout(said)) is null)
        {
            return null;
        }

        var agrees = what switch
        {
            ChangeKind.None => from is null,
            ChangeKind.Swapped => from is { } swapped && workout is { } kept && kept.Kind != swapped,
            ChangeKind.Skipped => from is not null && workout is null,
            _ => false,
        };
        return agrees ? new BeatToday(day, workout, new MorningChange(what, from)) : null;
    }

    // Tonight's dinner (release E fix round): no fields, the household gave no hour; the word unknown alone, the phone couldn't tell
    // even the hour; or the hour (a start inside the day, a length of a minute up to the longest the wire carries, ending by
    // midnight) with a word for away, home or unknown. Away and home never come without the hour.
    private static DinnerTonight? ReadDinner(JsonElement root)
    {
        if (Exactly(root, []))
        {
            return new DinnerTonight(null);
        }
        if (Exactly(root, UnreadFields))
        {
            return Pick(root, AwayField, PresenceWords, out var alone) && (DinnerPresence)alone == DinnerPresence.Unknown
                ? new DinnerTonight(null, Unread: true)
                : null;
        }
        if (!Exactly(root, DinnerFields)
            || !Whole(root, AtField, 0, MinutesInADay - 1, out var at)
            || !Whole(root, LengthField, 1, (long)BeatLimits.LongestDinner.TotalMinutes, out var length)
            || at + length > MinutesInADay
            || !Pick(root, AwayField, PresenceWords, out var presence))
        {
            return null;
        }

        return new DinnerTonight(new BeatDinner(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(at)), TimeSpan.FromMinutes(length), (DinnerPresence)presence));
    }

    // The zone limits are both there or both absent (P14 D2): a workout with no birthdate and too little history behind it
    // travels without them, and the wrist's Ease off has nothing to judge against.
    private static BeatWorkout? ReadWorkout(JsonElement element)
    {
        var limited = element.ValueKind == JsonValueKind.Object && element.TryGetProperty(FloorsField, out _);
        string[] fields = limited ? WorkoutFields : [.. WorkoutFields.Where(field => field is not FloorsField and not MaximumField)];
        if (!Only(element, fields)
            || !Id(element, IdField, BeatIds.IsWorkout, out var id)
            || !Pick(element, SportField, KindWords, out var sport)
            || !Whole(element, LengthField, 1, LongestSession, out var length)
            || !Whole(element, ZoneField, 1, 5, out var zone)
            || !Items(element, ExercisesField, BeatLimits.Exercises, out var entries) || entries.Count == 0)
        {
            return null;
        }

        ZoneLimits? limits = null;
        if (limited && (limits = ReadLimits(element)) is null)
        {
            return null;
        }

        var exercises = new List<BeatExercise>();
        foreach (var entry in entries)
        {
            if (ReadExercise(entry) is not { } exercise)
            {
                return null;
            }
            exercises.Add(exercise);
        }
        return new BeatWorkout(id, (BeatKind)sport, TimeSpan.FromMilliseconds(length), (int)zone, limits, exercises);
    }

    // Five rising floors and a maximum above them, heart rates each.
    private static ZoneLimits? ReadLimits(JsonElement element)
    {
        if (!Items(element, FloorsField, 5, out var said) || said.Count != 5
            || !Whole(element, MaximumField, BeatLimits.LowestHeart, BeatLimits.HighestHeart, out var maximum))
        {
            return null;
        }

        var floors = new List<int>();
        foreach (var floor in said)
        {
            if (!Number(floor, BeatLimits.LowestHeart, BeatLimits.HighestHeart, out var value) || (floors.Count > 0 && value <= floors[^1]))
            {
                return null;
            }
            floors.Add((int)value);
        }
        return maximum > floors[^1] ? new ZoneLimits(floors, (int)maximum) : null;
    }

    // An exercise: a name, its sets, and reps or a length (one or the other at least), a rest, and a tempo band or none.
    private static BeatExercise? ReadExercise(JsonElement entry)
    {
        if (!Only(entry, ExerciseFields)
            || !Text(entry, NameField, BeatLimits.Name, out var name) || string.IsNullOrWhiteSpace(name)
            || !Whole(entry, SetsField, 1, BeatLimits.Sets, out var sets)
            || !Whole(entry, RepsField, 0, BeatLimits.Reps, out var reps)
            || !Whole(entry, LengthField, 0, LongestSession, out var length)
            || !Whole(entry, RestField, 0, LongestRest, out var rest)
            || !Whole(entry, TempoLowField, 0, BeatLimits.FastestTempo, out var low)
            || !Whole(entry, TempoHighField, 0, BeatLimits.FastestTempo, out var high))
        {
            return null;
        }

        var band = (low == 0 && high == 0) || (low >= BeatLimits.SlowestTempo && low <= high);
        if ((reps == 0 && length == 0) || !band)
        {
            return null;
        }
        return new BeatExercise(name, (int)sets, (int)reps, TimeSpan.FromMilliseconds(length), TimeSpan.FromMilliseconds(rest), (int)low, (int)high);
    }

    // The session: its own id and its workout's, an end no earlier than its start and within the longest session, and
    // everything in it within that length, each series and list in order.
    private static BeatSession? ReadSession(JsonElement root)
    {
        if (!Exactly(root, SessionFields)
            || !Id(root, IdField, BeatIds.IsAct, out var id)
            || !Id(root, WorkoutField, BeatIds.IsWorkout, out var workout)
            || !Instant(root, StartField, out var start)
            || !Instant(root, EndField, out var end)
            || end < start || end - start > BeatLimits.Session
            || !Pick(root, EndedField, EndWords, out var ended)
            || !Whole(root, MetresField, 0, BeatLimits.Metres, out var metres))
        {
            return null;
        }

        var length = (long)(end - start).TotalSeconds;
        if (!Series(root, HeartField, length, BeatLimits.LowestHeart, BeatLimits.HighestHeart, out var heart)
            || !Series(root, CadenceField, length, 0, BeatLimits.Cadence, out var cadence)
            || !Items(root, SetsField, BeatLimits.SetsDone, out var setEntries)
            || !Items(root, EaseOffsField, BeatLimits.EaseOffs, out var markEntries))
        {
            return null;
        }

        var sets = new List<SetDone>();
        foreach (var entry in setEntries)
        {
            if (!Only(entry, SetFields)
                || !Whole(entry, ExerciseField, 0, BeatLimits.Exercises - 1, out var exercise)
                || !Whole(entry, SetField, 1, BeatLimits.Sets, out var set)
                || !Whole(entry, RepsField, 0, BeatLimits.Reps, out var reps)
                || !Whole(entry, AtField, sets.Count > 0 ? (long)sets[^1].At.TotalSeconds : 0, length, out var at))
            {
                return null;
            }
            sets.Add(new SetDone((int)exercise, (int)set, (int)reps, TimeSpan.FromSeconds(at)));
        }

        var marks = new List<EaseOffMark>();
        foreach (var entry in markEntries)
        {
            if (!Only(entry, EaseOffFields)
                || !Whole(entry, AtField, marks.Count > 0 ? (long)marks[^1].At.TotalSeconds : 0, length, out var at)
                || !Pick(entry, WhyField, WhyWords, out var why))
            {
                return null;
            }
            marks.Add(new EaseOffMark(TimeSpan.FromSeconds(at), (EaseOffReason)why));
        }

        return new BeatSession(id, workout, start, end, (SessionEnd)ended,
            [.. heart.Select(point => new HeartPoint(point.At, point.Value))],
            [.. cadence.Select(point => new CadencePoint(point.At, point.Value))],
            (int)metres, sets, marks);
    }

    // A series: pairs of whole numbers, the seconds strictly rising and within the session, each reading in its range.
    private static bool Series(JsonElement root, string field, long length, int least, int most, out List<(TimeSpan At, int Value)> points)
    {
        points = [];
        if (!Items(root, field, BeatLimits.SeriesPoints, out var entries))
        {
            return false;
        }
        var last = -1L;
        foreach (var entry in entries)
        {
            if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != 2
                || !Number(entry[0], last + 1, length, out var at) || !Number(entry[1], least, most, out var value))
            {
                return false;
            }
            last = at;
            points.Add((TimeSpan.FromSeconds(at), (int)value));
        }
        return true;
    }

    // ---- fields ----

    // A message: the envelope's fields and the kind's own, each once, and no other.
    private static bool Exactly(JsonElement root, string[] fields) => Only(root, [.. Envelope, .. fields]);

    // An object holding these fields, each once, and no other.
    private static bool Only(JsonElement element, string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var names = element.EnumerateObject().Select(property => property.Name).ToList();
        return names.Count == fields.Length && names.Distinct(StringComparer.Ordinal).Count() == names.Count
            && names.All(name => fields.Contains(name, StringComparer.Ordinal));
    }

    private static bool Day(JsonElement element, out DateOnly day)
    {
        day = default;
        return Text(element, DayField, DayFormat.Length, out var text)
            && DateOnly.TryParseExact(text, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    // A string of up to the longest characters, empty allowed.
    private static bool Text(JsonElement element, string field, int longest, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String
            || said.GetString() is not { } text || text.Length > longest)
        {
            return false;
        }
        value = text;
        return true;
    }

    private static bool Id(JsonElement element, string field, Func<string?, bool> shape, out string value) =>
        Text(element, field, BeatIds.MaxActLength, out value) && shape(value);

    // A whole number from the least to the most, both included.
    private static bool Whole(JsonElement element, string field, long least, long most, out long value)
    {
        value = 0;
        return element.TryGetProperty(field, out var said) && Number(said, least, most, out value);
    }

    private static bool Number(JsonElement said, long least, long most, out long value)
    {
        value = 0;
        return said.ValueKind == JsonValueKind.Number && said.TryGetInt64(out value) && value >= least && value <= most;
    }

    // Whole Unix milliseconds, no earlier than 1970 and within what a DateTimeOffset holds.
    private static bool Instant(JsonElement element, string field, out DateTimeOffset value)
    {
        value = default;
        if (!Whole(element, field, 0, LastInstant, out var milliseconds))
        {
            return false;
        }
        value = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        return true;
    }

    private static bool Pick(JsonElement element, string field, string[] words, out int index)
    {
        index = -1;
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        index = Array.IndexOf(words, said.GetString());
        return index >= 0;
    }

    private static bool Items(JsonElement element, string field, int most, out List<JsonElement> items)
    {
        items = [];
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.Array || said.GetArrayLength() > most)
        {
            return false;
        }
        items = [.. said.EnumerateArray()];
        return true;
    }
}
