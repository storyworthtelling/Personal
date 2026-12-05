using Codex.Domain.Music;
using Constitution.Domain.Calendar;
using Constitution.Domain.Workouts;
using Constitution.Infrastructure.Workouts;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// Today's workout for the wrist (P14 D2, W-7.1.2; A25, A26), from the week the last run saved. Pure.
///
/// <para>"Today" is the day on the owner's own clock, as the Today clipping reads it (<see cref="TodayPlanFromRecord"/>). The run's word
/// for the day (<see cref="StoredToday"/>) is the adapted session: a kind other than the placed one is the morning's swap, an empty day
/// where a session was placed is its skip. The owner's skip on the Workouts tab is a skip too; a move on the tab is not read here (the
/// tab's moves are for the calendar). A rest day is the day alone. An unreadable week, or a kind this app never wrote, is not answered
/// at all (null): the wrist asks again, and a guess would be a wrong workout.</para>
///
/// <para>Strength takes each exercise's dose from the progression ledger (<c>doseOf</c>), else <see cref="StartingDose"/>, with
/// <see cref="StrengthRest"/> between sets; every other kind is its length in equal parts, one per exercise. The tempo band is Score's
/// band for the session's headline tempo (A85).</para>
/// </summary>
public static class BeatTodayPlan
{
    /// <summary>The rest between strength sets. Chosen, not measured (a beginner's minute and a half).</summary>
    public static readonly TimeSpan StrengthRest = TimeSpan.FromSeconds(90);

    /// <summary>An exercise the ledger has no dose for starts where the ladder does: two sets of eight.</summary>
    public static readonly ExerciseDose StartingDose = new(2, 8, 0);

    public static BeatToday? For(
        WorkoutWeekRecordRead record,
        string person,
        DateTimeOffset now,
        TimeZoneInfo zone,
        bool skippedByHand,
        Func<string, ExerciseDose?> doseOf,
        ZoneLimits? limits)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(doseOf);

        var day = ZoneClock.DayOf(now, zone);
        if (record is WorkoutWeekRecordRead.Unreadable)
        {
            return null;
        }

        if (record is not WorkoutWeekRecordRead.Held held)
        {
            return Rest(day);
        }

        var placed = held.Week.Sessions.FirstOrDefault(item => Same(item.Person, person) && item.Day == day);
        var said = held.Week.Today.FirstOrDefault(item => Same(item.Person, person) && item.Day == day);

        BeatKind? placedKind = null;
        if (placed is not null)
        {
            if (WorkoutWireNames.SessionKindOf(placed.Kind) is not { } kind || placed.Minutes <= 0)
            {
                return null;
            }

            placedKind = KindOf(kind);
        }

        BeatWorkout? workout;
        var change = MorningChange.None;
        if (said is not null && said.Kind is null)
        {
            // The run emptied the day: a skip of whatever was placed, or a rest day.
            return placedKind is { } from ? new BeatToday(day, null, new MorningChange(ChangeKind.Skipped, from)) : Rest(day);
        }

        if (said is { Kind: { } saidWord })
        {
            if (WorkoutWireNames.SessionKindOf(saidWord) is not { } saidKind || said.Minutes is not > 0)
            {
                return null;
            }

            var kind = KindOf(saidKind);
            var names = said.Exercises ?? (kind == placedKind ? placed!.Exercises : null);
            workout = Workout(person, day, kind, said.Minutes.Value, names, said.ScoreBpm, doseOf, limits);
            if (placedKind is { } from && from != kind)
            {
                change = new MorningChange(ChangeKind.Swapped, from);
            }
        }
        else if (placed is not null)
        {
            workout = Workout(person, day, placedKind!.Value, placed.Minutes, placed.Exercises, placed.ScoreBpm, doseOf, limits);
        }
        else
        {
            return Rest(day);
        }

        if (skippedByHand)
        {
            return new BeatToday(day, null, new MorningChange(ChangeKind.Skipped, placedKind ?? workout.Kind));
        }

        return new BeatToday(day, workout, change);
    }

    /// <summary>
    /// A planned session's id on the wire: a digest of the person, the day and the kind (<see cref="BeatIds.Workout"/>), so the
    /// watch never holds a name or a date, and the same session keeps the same id from one answer to the next.
    /// </summary>
    public static string WorkoutId(string person, DateOnly day, BeatKind kind)
    {
        ArgumentNullException.ThrowIfNull(person);
        return BeatIds.Workout($"{person.Trim().ToLowerInvariant()}\n{day:yyyy-MM-dd}\n{BeatCodec.Word(kind)}");
    }

    /// <summary>The kind a workout id was made for, by this person on this day; null for an id that is none of them.</summary>
    public static BeatKind? KindOfWorkout(string? id, string person, DateOnly day)
    {
        foreach (var kind in Enum.GetValues<BeatKind>())
        {
            if (string.Equals(WorkoutId(person, day, kind), id, StringComparison.Ordinal))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>The wrist's kind for the planner's.</summary>
    public static BeatKind KindOf(SessionKind kind) => kind switch
    {
        SessionKind.Strength => BeatKind.Strength,
        SessionKind.OutdoorCardio => BeatKind.Run,
        SessionKind.Treadmill => BeatKind.Treadmill,
        SessionKind.Mobility => BeatKind.Mobility,
        SessionKind.GentleWalk => BeatKind.Walk,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of session has no kind on the watch. Give it one on purpose."),
    };

    /// <summary>The heart-rate zone a kind aims for. Chosen, not measured: gentle work in zone 1 or 2, the rest in zone 3.</summary>
    public static int ZoneFor(BeatKind kind) => kind switch
    {
        BeatKind.Mobility => 1,
        BeatKind.Walk => 2,
        _ => 3,
    };

    private static BeatToday Rest(DateOnly day) => new(day, null, MorningChange.None);

    private static BeatWorkout Workout(
        string person,
        DateOnly day,
        BeatKind kind,
        int minutes,
        IReadOnlyList<string>? names,
        int? bpm,
        Func<string, ExerciseDose?> doseOf,
        ZoneLimits? limits)
    {
        var length = TimeSpan.FromMinutes(Math.Min(minutes, BeatLimits.Session.TotalMinutes));
        var parts = (names ?? [])
            .Select(name => name?.Trim() ?? string.Empty)
            .Where(name => name.Length > 0)
            .Select(name => name.Length > BeatLimits.Name ? name[..BeatLimits.Name].TrimEnd() : name)
            .Take(BeatLimits.Exercises)
            .ToList();
        if (parts.Count == 0)
        {
            parts.Add(BeatWords.Title(kind));
        }

        var (low, high) = bpm is { } tempo ? TempoBands.Range(TempoBands.Of(tempo)) : (0, 0);
        var share = TimeSpan.FromSeconds(Math.Max(1, (int)(length.TotalSeconds / parts.Count)));
        var exercises = parts.Select(name =>
        {
            if (kind == BeatKind.Strength)
            {
                var dose = doseOf(name) ?? StartingDose;
                return new BeatExercise(name, Math.Clamp(dose.Sets, 1, BeatLimits.Sets), Math.Clamp(dose.Reps, 1, BeatLimits.Reps), TimeSpan.Zero, StrengthRest, low, high);
            }

            return new BeatExercise(name, 1, 0, share, TimeSpan.Zero, low, high);
        }).ToList();

        return new BeatWorkout(WorkoutId(person, day, kind), kind, length, ZoneFor(kind), limits, exercises);
    }

    private static bool Same(string? left, string? right) => string.Equals(left?.Trim(), right?.Trim(), StringComparison.OrdinalIgnoreCase);
}
