namespace Constitution.Domain.Notices;

/// <summary>
/// The cause keys of <see cref="NoticeKind.RunFailed"/>: one per weekly run, so a failed meal pass never clears the workout's notice or the reverse.
/// Frozen words: the board is in memory, but the notice's cause travels with it into the Waiting page.
/// </summary>
public static class RunFailureCauses
{
    /// <summary>The workout week run (planned, placed and sent).</summary>
    public const string Workout = "run:workout";

    /// <summary>The meal pass (the meal run, the deadline step and the recipe hour).</summary>
    public const string Meals = "run:meals";
}
