using Constitution.Infrastructure.Workouts;
using Watch.Domain.Beat;

namespace Constitution.Tests.Beat;

/// <summary>Invented weeks and sessions for Beat's phone half (P14 D2): Sam and Lee, no real plan, heart or day.</summary>
internal static class BeatFakes
{
    public const string Sam = "Sam";

    public const string Lee = "Lee";

    public static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;

    /// <summary>A Sunday, the planning week's start.</summary>
    public static readonly DateOnly WeekStart = new(2026, 3, 8);

    /// <summary>A Wednesday of that week.</summary>
    public static readonly DateOnly Day = new(2026, 3, 11);

    public static readonly DateTimeOffset Morning = new(2026, 3, 11, 6, 30, 0, TimeSpan.Zero);

    public static StoredSession Placed(string person, DateOnly day, string kind, int minutes, params string[] exercises) =>
        new(person, day, new DateTimeOffset(day.ToDateTime(new TimeOnly(18, 0)), TimeSpan.Zero), kind, minutes, kind != "Mobility",
            [person], "None", exercises, 137);

    public static StoredToday Said(string person, DateOnly day, string? kind, int? minutes, int? bpm, IReadOnlyList<string>? exercises = null) =>
        new(person, day, kind, kind is null ? null : new TimeOnly(18, 0), minutes, bpm) { Exercises = exercises };

    public static WorkoutWeekRecordRead Week(IReadOnlyList<StoredSession> sessions, IReadOnlyList<StoredToday> today) =>
        new WorkoutWeekRecordRead.Held(new StoredWorkoutWeek(WeekStart, Morning.AddDays(-3), sessions, [], [], today));

    public static BeatSession Session(string id, string workout, DateTimeOffset start, int minutes, IReadOnlyList<HeartPoint>? heart = null, int metres = 0, IReadOnlyList<CadencePoint>? cadence = null) =>
        new(id, workout, start, start.AddMinutes(minutes), SessionEnd.Done, heart ?? [], cadence ?? [], metres, [], []);

    public static IReadOnlyList<HeartPoint> Heart(params int[] readings) =>
        [.. readings.Select((bpm, index) => new HeartPoint(TimeSpan.FromSeconds(5 * index), bpm))];
}
