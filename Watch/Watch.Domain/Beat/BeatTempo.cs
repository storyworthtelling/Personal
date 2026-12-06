using Watch.Domain.Wave;

namespace Watch.Domain.Beat;

/// <summary>
/// What Beat tells Wave the tempo is (P14 D4, W-7.1.6, PC3, A21, A85). On foot, the steps a minute, which win over the plan;
/// before the steps are in, the plan's band. Strength, a ride, a row and mobility play to the plan's band (Health Services offers
/// no pedalling or stroke rate). A band is told as its middle, inside Score's dial. Nothing is told before Start, after the end,
/// or with neither steps nor a band. Pure.
/// </summary>
public static class BeatTempo
{
    public static int? For(BeatWorkout workout, SessionRun run, int? cadence)
    {
        ArgumentNullException.ThrowIfNull(workout);
        ArgumentNullException.ThrowIfNull(run);
        if (run.Step is not (RunStep.Set or RunStep.Rest))
        {
            return null;
        }
        if (HealthPlan.OnFoot(workout.Kind) && cadence is { } steps)
        {
            return steps;
        }
        return Middle(workout.Exercises[run.Exercise]);
    }

    // A band's middle, rounded half up, inside Score's dial; none when the exercise carries no band.
    private static int? Middle(BeatExercise exercise)
    {
        if (exercise.TempoLow <= 0 || exercise.TempoHigh < exercise.TempoLow)
        {
            return null;
        }
        var middle = (int)Math.Round((exercise.TempoLow + exercise.TempoHigh) / 2.0, MidpointRounding.AwayFromZero);
        return Math.Clamp(middle, CadenceTempo.Slowest, CadenceTempo.Fastest);
    }
}

/// <summary>
/// How often Beat tells Wave (P14 D4): the first beat at once, a changed beat no sooner than <see cref="Least"/> after the last
/// telling, the same beat again every <see cref="Resend"/>, so Wave's <see cref="TempoLead.Fresh"/> window never lapses while a
/// session runs. Pure: the clock is passed in.
/// </summary>
public sealed class TempoPace
{
    /// <summary>The least time between two tellings. Chosen, not measured.</summary>
    public static readonly TimeSpan Least = TimeSpan.FromSeconds(2);

    /// <summary>How often the same beat is told again. Chosen, not measured: three tellings inside Wave's window.</summary>
    public static readonly TimeSpan Resend = TimeSpan.FromSeconds(5);

    private int? told;
    private TimeSpan toldAt;

    public bool Due(int beat, TimeSpan now)
    {
        var wait = told == beat ? Resend : Least;
        if (told is not null && now - toldAt < wait)
        {
            return false;
        }
        told = beat;
        toldAt = now;
        return true;
    }
}
