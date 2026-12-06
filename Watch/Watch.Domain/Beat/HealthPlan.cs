namespace Watch.Domain.Beat;

/// <summary>
/// The exercises Beat asks Health Services for, one a kind (P14 D4, W-7.1.4). Named for Health Services' own
/// <c>ExerciseType</c>s, which the head maps to; a pure copy, so the plan is tested without the binding.
/// </summary>
public enum HealthExercise
{
    Running,
    RunningTreadmill,
    Walking,
    BikingStationary,
    RowingMachine,
    StrengthTraining,
    Stretching,
}

/// <summary>What Beat measures in a session. Never a route or a location (A23): Health Services is told GPS is off.</summary>
public enum HealthMetric
{
    /// <summary>Heart rate, a sample a reading (<c>HEART_RATE_BPM</c>).</summary>
    HeartRate,

    /// <summary>Steps a minute, on foot only (<c>STEPS_PER_MINUTE</c>).</summary>
    Cadence,

    /// <summary>The distance so far (<c>DISTANCE_TOTAL</c>).</summary>
    Distance,
}

/// <summary>Why a session records less than it might: a permission refused, or a watch that can't record the kind.</summary>
public enum SensorTrouble
{
    None,

    /// <summary>Heart rate's permission refused: no heart is recorded, and Ease off can't be judged.</summary>
    HeartRefused,

    /// <summary>Activity recognition refused on a session on foot: no cadence is recorded.</summary>
    StepsRefused,

    /// <summary>Health Services is not on this watch, or doesn't offer this kind of exercise.</summary>
    Unavailable,
}

/// <summary>What one session asks Health Services for, and what the watch can't measure of what the kind wants.</summary>
public sealed record HealthRequest(HealthExercise Exercise, IReadOnlyList<HealthMetric> Metrics, IReadOnlyList<HealthMetric> Unsupported);

/// <summary>
/// What Beat asks Health Services for (P14 D4, W-7.1.4, A23, A85): an exercise of the session's kind, heart rate always, steps a
/// minute and distance on foot, distance for a ride and a row (Health Services 1.1.0-alpha03 has no pedalling or stroke rate),
/// heart rate alone for strength and mobility (A85: strength plays to the plan's band). What the watch can't measure is left out
/// of the request and counted, never asked for and refused. Pure.
/// </summary>
public static class HealthPlan
{
    public static HealthExercise ExerciseFor(BeatKind kind) => kind switch
    {
        BeatKind.Run => HealthExercise.Running,
        BeatKind.Walk => HealthExercise.Walking,
        BeatKind.Treadmill => HealthExercise.RunningTreadmill,
        BeatKind.Cycle => HealthExercise.BikingStationary,
        BeatKind.Row => HealthExercise.RowingMachine,
        BeatKind.Strength => HealthExercise.StrengthTraining,
        BeatKind.Mobility => HealthExercise.Stretching,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not one of Beat's kinds."),
    };

    /// <summary>A run, a walk or the treadmill: steps a minute are the cadence.</summary>
    public static bool OnFoot(BeatKind kind) => kind is BeatKind.Run or BeatKind.Walk or BeatKind.Treadmill;

    /// <summary>A session that goes somewhere: the run screen (time, readings, distance) rather than sets.</summary>
    public static bool Moving(BeatKind kind) => OnFoot(kind) || kind is BeatKind.Cycle or BeatKind.Row;

    /// <summary>Whether the session needs activity recognition: steps a minute are counted only on foot.</summary>
    public static bool NeedsSteps(BeatKind kind) => OnFoot(kind);

    /// <summary>What the kind wants measured, in the order the screen shows it.</summary>
    public static IReadOnlyList<HealthMetric> Wanted(BeatKind kind) =>
        OnFoot(kind) ? [HealthMetric.HeartRate, HealthMetric.Cadence, HealthMetric.Distance]
        : Moving(kind) ? [HealthMetric.HeartRate, HealthMetric.Distance]
        : [HealthMetric.HeartRate];

    /// <param name="supported">What this watch offers for the kind's exercise.</param>
    public static HealthRequest For(BeatKind kind, IEnumerable<HealthMetric> supported)
    {
        ArgumentNullException.ThrowIfNull(supported);
        var offered = supported.ToHashSet();
        var wanted = Wanted(kind);
        return new HealthRequest(ExerciseFor(kind), wanted.Where(offered.Contains).ToList(), wanted.Where(metric => !offered.Contains(metric)).ToList());
    }

    /// <summary>
    /// What the kind wants that the permissions allow (release D fix round): the heart rate needs the heart's permission; steps a
    /// minute need activity recognition; and distance on foot needs it too, since with GPS off Health Services counts it from the
    /// steps, so a refusal there would refuse the whole exercise. The heart refused leaves the steps and distance that were granted.
    /// </summary>
    /// <param name="heart">The heart's permission granted.</param>
    /// <param name="steps">Activity recognition granted, or not asked (a kind not on foot).</param>
    public static IReadOnlyList<HealthMetric> Allowed(BeatKind kind, bool heart, bool steps) =>
        Wanted(kind).Where(metric => metric switch
        {
            HealthMetric.HeartRate => heart,
            HealthMetric.Cadence => steps,
            HealthMetric.Distance => steps || !OnFoot(kind),
            _ => false,
        }).ToList();

    /// <summary>What the permissions' answer leaves out: the heart first, since without it Ease off can't be judged.</summary>
    public static SensorTrouble Trouble(BeatKind kind, bool heart, bool steps) =>
        !heart ? SensorTrouble.HeartRefused
        : !steps && NeedsSteps(kind) ? SensorTrouble.StepsRefused
        : SensorTrouble.None;
}
