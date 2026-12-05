namespace Watch.Domain.Wave;

/// <summary>
/// How much of what plays on the watch is fetched ahead (A17: everything streams, nothing downloads; P14 C3, chosen, not
/// measured): the player looks <see cref="Ahead"/> past where it plays, in memory, and never more than <see cref="Bytes"/>.
/// It holds the item playing and the next one only (<see cref="WristPlan.Window"/>), so as the first nears its end the rest of
/// the look-ahead is the next one's start: up to <see cref="Ahead"/> of it, and nothing past that. Nothing is written to disk.
/// </summary>
public static class WaveBuffer
{
    /// <summary>How far past the playhead the player fetches.</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromMinutes(1);

    /// <summary>The least it keeps ahead before it fetches again.</summary>
    public static readonly TimeSpan Least = TimeSpan.FromSeconds(15);

    /// <summary>What it needs before it starts.</summary>
    public static readonly TimeSpan ToStart = TimeSpan.FromMilliseconds(2500);

    /// <summary>What it needs before it starts again after running dry.</summary>
    public static readonly TimeSpan ToResume = TimeSpan.FromSeconds(5);

    /// <summary>The byte budget of everything fetched ahead, held in the player's memory.</summary>
    public const int Bytes = 8 * 1024 * 1024;

    /// <summary>The densest audio the budget is sized for, in kilobits a second (a lossless rip runs to about this).</summary>
    public const int DensestKilobits = 1000;
}
