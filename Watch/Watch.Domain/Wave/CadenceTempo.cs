namespace Watch.Domain.Wave;

/// <summary>What cadence tempo asks of the player.</summary>
public enum TempoMove
{
    /// <summary>Nothing to change.</summary>
    Hold,

    /// <summary>Fade to <see cref="TempoStep.Next"/>, a queued track near the new tempo.</summary>
    Crossfade,
}

/// <summary>One decision: the move, and the track faded to.</summary>
public sealed record TempoStep(TempoMove Move, string? Next)
{
    public static TempoStep Hold { get; } = new(TempoMove.Hold, null);
}

/// <summary>
/// Cadence tempo (P14 C5, W-6.1.9, A21, A85): steps a minute set the beat for walking and running, one beat a step, on
/// Score's dial (<see cref="Slowest"/> to <see cref="Fastest"/>). A track whose own tempo keeps step plays on; otherwise the
/// player fades to a queued track that does, chosen as Score's Workout chooses (<see cref="TempoMatch"/>); with none near, the
/// track plays on. Music always plays as recorded (owner's ruling, Dec 2026, in place of A84's stretch of up to 5%): the match
/// is in which track plays. So it doesn't hunt: a cadence within <see cref="Band"/>% of the tempo changes nothing, a new one
/// must hold for <see cref="Settle"/> before the tempo follows, and the tempo moves at most once every <see cref="Gap"/>.
/// Standing still keeps the tempo (a crossing is not the end of a run). The cadence it is given is already the meter's average
/// (<see cref="CadenceMeter"/>). Pure: the head feeds the sensor and applies what this decides.
/// </summary>
public sealed class CadenceTempo
{
    /// <summary>Score's dial: below this it is a stroll.</summary>
    public const int Slowest = 90;

    /// <summary>Score's dial: past here a runner matches every other beat anyway.</summary>
    public const int Fastest = 180;

    /// <summary>A cadence within this many percent of the tempo changes nothing.</summary>
    public const int Band = 3;

    /// <summary>How long a new cadence must hold before the tempo follows it.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(10);

    /// <summary>The least time between two changes of tempo.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(20);

    private DateTimeOffset? driftSince;
    private DateTimeOffset? changedAt;

    /// <summary>The tempo the music is to keep, in beats a minute, or null before one has settled.</summary>
    public int? Target { get; private set; }

    /// <summary>One reading of the cadence (null while unknown), with the track playing (null for none) and the queued tracks after it.</summary>
    public TempoStep Heard(int? stepsPerMinute, TempoTrack? playing, IReadOnlyList<TempoTrack> queued, DateTimeOffset now)
    {
        if (Gaits.Of(stepsPerMinute) is not (Gait.Walking or Gait.Running))
        {
            driftSince = null;
            return TempoStep.Hold;
        }

        var wanted = Math.Clamp(stepsPerMinute!.Value, Slowest, Fastest);
        if (Target is { } target && Math.Abs(wanted - target) * 100 < Band * target)
        {
            driftSince = null;
            return TempoStep.Hold;
        }

        driftSince ??= now;
        if (now - driftSince < Settle || (changedAt is { } changed && now - changed < Gap))
        {
            return TempoStep.Hold;
        }

        Target = wanted;
        changedAt = now;
        driftSince = null;
        return Move(playing, queued, wanted);
    }

    /// <summary>Tempo turned off: the tempo is forgotten.</summary>
    public void Off()
    {
        Target = null;
        driftSince = null;
        changedAt = null;
    }

    private static TempoStep Move(TempoTrack? playing, IReadOnlyList<TempoTrack> queued, int target)
    {
        if (playing is null || TempoMatch.Distance(playing.Bpm, target) <= TempoMatch.Tolerance)
        {
            return TempoStep.Hold;
        }
        return TempoMatch.Pick(queued.Where(track => track.Id != playing.Id), target) is { } near
            ? new TempoStep(TempoMove.Crossfade, near.Id)
            : TempoStep.Hold;
    }
}
