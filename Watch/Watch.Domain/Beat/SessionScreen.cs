namespace Watch.Domain.Beat;

/// <summary>A set as the mockup draws it: the exercise, "Set 2 of 3", the reps (or the time to hold), and the prompt.</summary>
public sealed record SetScreen(string Name, string SetLine, string? Big, string? Unit, string Prompt);

/// <summary>A rest: the time left, how much of the ring is left, and what comes next.</summary>
public sealed record RestScreen(string Clock, double Fraction, string? Next);

/// <summary>Done: the title, and how long it took and how many exercises. Nothing to praise or score (A29).</summary>
public sealed record DoneScreen(string Title, string Summary);

/// <summary>
/// The session's screens (P14 D3, W-7.1.3, A23; mock: A set, Rest, Done), read from the plan and the run. Pure: the clock
/// is passed in.
/// </summary>
public static class SessionScreen
{
    /// <summary>The word over the rest's clock (mock: Rest).</summary>
    public const string RestHeading = "Rest";

    public static SetScreen Set(BeatWorkout workout, SessionRun run)
    {
        ArgumentNullException.ThrowIfNull(workout);
        ArgumentNullException.ThrowIfNull(run);
        var exercise = workout.Exercises[run.Exercise];
        var (big, unit) = exercise.Reps > 0
            ? (exercise.Reps.ToString(System.Globalization.CultureInfo.InvariantCulture), BeatWords.Reps)
            : exercise.Length > TimeSpan.Zero ? (BeatWords.Clock(exercise.Length), null) : ((string?)null, (string?)null);
        return new SetScreen(exercise.Name, BeatWords.SetOf(run.Set, exercise.Sets), big, unit, BeatWords.TapWhenDone);
    }

    /// <summary>The rest after the set just done: its exercise's rest running down, and the next set's exercise.</summary>
    public static RestScreen Rest(BeatWorkout workout, SessionRun run, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(workout);
        ArgumentNullException.ThrowIfNull(run);
        var exercise = workout.Exercises[run.Exercise];
        var left = run.RestLeft(now) ?? TimeSpan.Zero;
        var fraction = exercise.Rest > TimeSpan.Zero ? Math.Clamp(left / exercise.Rest, 0, 1) : 0;
        var next = run.Set < exercise.Sets ? exercise : run.Exercise + 1 < workout.Exercises.Count ? workout.Exercises[run.Exercise + 1] : null;
        return new RestScreen(BeatWords.Clock(left), fraction, next is null ? null : BeatWords.Next(next.Name));
    }

    /// <summary>The heart rate under a set's prompt (mock: A set, "112 bpm"), once one is in; null before.</summary>
    public static string? Heart(int? bpm) => bpm is { } heart ? $"{heart.ToString(System.Globalization.CultureInfo.InvariantCulture)} {BeatWords.Bpm}" : null;

    public static DoneScreen Done(BeatWorkout workout, DateTimeOffset started, DateTimeOffset ended)
    {
        ArgumentNullException.ThrowIfNull(workout);
        var took = ended > started ? ended - started : TimeSpan.Zero;
        return new DoneScreen(BeatWords.Title(workout.Kind), BeatWords.Summary(took, workout.Exercises.Count));
    }
}
