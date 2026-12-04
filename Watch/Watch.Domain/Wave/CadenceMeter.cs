namespace Watch.Domain.Wave;

/// <summary>How the owner is moving, by cadence: release C reads walking and running only (A85).</summary>
public enum Gait
{
    Still,
    Walking,
    Running,
}

/// <summary>A gait from steps a minute. Walking from 60, running from 140: chosen, not measured.</summary>
public static class Gaits
{
    public const int WalkingFrom = 60;

    public const int RunningFrom = 140;

    /// <summary>The gait, or null when the cadence isn't known yet.</summary>
    public static Gait? Of(int? stepsPerMinute) => stepsPerMinute switch
    {
        null => null,
        < WalkingFrom => Gait.Still,
        < RunningFrom => Gait.Walking,
        _ => Gait.Running,
    };
}

/// <summary>
/// Steps a minute from the watch's own step counter (P14 C5, W-6.1.9, A85): its running count and when each reading came (the
/// sensor's own clock), averaged over the last <see cref="Window"/>, which is the smoothing; a count that stops coming for
/// <see cref="Stale"/> is standing still, and one that goes back (the watch restarted) starts again. Held in memory only.
/// </summary>
public sealed class CadenceMeter
{
    /// <summary>How far back the steps are averaged.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    /// <summary>How little the readings may span before a cadence is said.</summary>
    public static readonly TimeSpan Least = TimeSpan.FromSeconds(5);

    /// <summary>No new step for this long is standing still.</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromSeconds(10);

    private readonly LinkedList<(long Steps, TimeSpan At)> readings = new();

    public void Add(long steps, TimeSpan at)
    {
        if (readings.Last is { } last && (steps < last.Value.Steps || at < last.Value.At))
        {
            readings.Clear();
        }
        readings.AddLast((steps, at));
        while (readings.First is { } first && at - first.Value.At > Window)
        {
            readings.RemoveFirst();
        }
    }

    /// <summary>Steps a minute as of <paramref name="now"/>, 0 standing still, or null when too little is known yet.</summary>
    public int? StepsPerMinute(TimeSpan now)
    {
        if (readings.Last is not { } last)
        {
            return null;
        }
        if (now - last.Value.At > Stale)
        {
            return 0;
        }
        var first = readings.First!.Value;
        var span = last.Value.At - first.At;
        if (span < Least)
        {
            return null;
        }
        return (int)Math.Round((last.Value.Steps - first.Steps) / span.TotalMinutes, MidpointRounding.AwayFromZero);
    }

    public void Clear() => readings.Clear();
}
