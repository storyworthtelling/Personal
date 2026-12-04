namespace Watch.Domain.Wave;

/// <summary>
/// The move to a track near a new tempo (A21, A84): over <see cref="Length"/>, five and a half seconds, the playing track falls
/// to nothing on an equal-power curve, the new one starts at the quietest (<see cref="Half"/>) and rises. One player holds one
/// item, so the two never sound together: a fade through, not an overlap.
/// </summary>
public static class TempoFade
{
    public static readonly TimeSpan Length = TimeSpan.FromSeconds(5.5);

    public static readonly TimeSpan Half = Length / 2;

    /// <summary>How often the head sets the volume while it fades.</summary>
    public static readonly TimeSpan Step = TimeSpan.FromMilliseconds(100);

    /// <summary>The player's volume, 0 to 1, this far into the fade.</summary>
    public static double Volume(TimeSpan elapsed)
    {
        if (elapsed <= TimeSpan.Zero || elapsed >= Length)
        {
            return 1;
        }
        return elapsed < Half
            ? Math.Cos(Math.PI / 2 * (elapsed / Half))
            : Math.Sin(Math.PI / 2 * ((elapsed - Half) / Half));
    }

    /// <summary>Whether the new track has started by now.</summary>
    public static bool Switched(TimeSpan elapsed) => elapsed >= Half;

    public static bool Done(TimeSpan elapsed) => elapsed >= Length;
}
