namespace Watch.Domain.Wave;

/// <summary>What cadence tempo asks of the player.</summary>
public enum TempoMove
{
    /// <summary>Nothing to change.</summary>
    Hold,

    /// <summary>Play the track playing at <see cref="TempoStep.Rate"/>, its pitch kept.</summary>
    Stretch,

    /// <summary>Fade to <see cref="TempoStep.Next"/>, a queued track near the new tempo, and play it at <see cref="TempoStep.Rate"/>.</summary>
    Crossfade,
}

/// <summary>One decision: the move, the speed in the wire's thousandths, and the track faded to.</summary>
public sealed record TempoStep(TempoMove Move, int Rate, string? Next)
{
    public static TempoStep Hold { get; } = new(TempoMove.Hold, 0, null);
}

/// <summary>
/// Cadence tempo (P14 C5, W-6.1.9, A21, A84, A85): steps a minute set the beat for walking and running, one beat a step, on
/// Score's dial (<see cref="Slowest"/> to <see cref="Fastest"/>). When the track playing is within 5% of the new tempo (half or
/// double time counting) it is stretched, its pitch kept; otherwise the player fades to a queued track near it, chosen as
/// Score's Workout chooses (<see cref="TempoMatch"/>), stretched the rest of the way; with none near, the track is stretched as
/// far as 5% and no further. So it doesn't hunt: a cadence within <see cref="Band"/>% of the tempo changes nothing, a new one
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

    /// <summary>How far a track may be stretched, in thousandths either way (A84's 5%).</summary>
    public const int MostStretch = 50;

    /// <summary>A cadence within this many percent of the tempo changes nothing.</summary>
    public const int Band = 3;

    private const int Recorded = PlaybackRate.Recorded;

    /// <summary>How long a new cadence must hold before the tempo follows it.</summary>
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(10);

    /// <summary>The least time between two changes of tempo.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromSeconds(20);

    private DateTimeOffset? driftSince;
    private DateTimeOffset? changedAt;

    /// <summary>The tempo the music is to keep, in beats a minute, or null before one has settled.</summary>
    public int? Target { get; private set; }

    /// <summary>The speed asked of the player last, in thousandths.</summary>
    public int Rate { get; private set; } = Recorded;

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

    /// <summary>A new track began: it is stretched toward the tempo, as far as 5%; before a tempo, it plays as recorded.</summary>
    public TempoStep Arrived(TempoTrack? playing)
    {
        if (playing is null)
        {
            return TempoStep.Hold;
        }
        var rate = Target is { } target && TempoMatch.Effective(playing.Bpm, target) is > 0 and var natural ? Within(target, natural) : Recorded;
        return Stretched(rate);
    }

    /// <summary>
    /// A crossfade that didn't happen (fix round, finding 11): the queue refused the track near the tempo, or the player had
    /// nothing after the one playing, so that one plays on. It is stretched toward the tempo as far as 5% (as recorded when it
    /// isn't measured), and that rate, never the crossfade's, is the one kept. Always a move, since the crossfade's rate was
    /// never applied. The tempo stands: the runner's cadence is what it was.
    /// </summary>
    public TempoStep Unfaded(TempoTrack? playing)
    {
        if (playing is null)
        {
            return TempoStep.Hold;
        }
        Rate = Target is { } target && TempoMatch.Effective(playing.Bpm, target) is > 0 and var natural ? Within(target, natural) : Recorded;
        return new TempoStep(TempoMove.Stretch, Rate, null);
    }

    /// <summary>Tempo turned off: the music goes back to as recorded, and the tempo is forgotten.</summary>
    public TempoStep Off()
    {
        Target = null;
        driftSince = null;
        changedAt = null;
        return Stretched(Recorded);
    }

    private TempoStep Move(TempoTrack? playing, IReadOnlyList<TempoTrack> queued, int target)
    {
        if (playing is null)
        {
            return TempoStep.Hold;
        }

        var natural = TempoMatch.Effective(playing.Bpm, target);
        if (natural > 0 && Math.Abs(target - natural) * 1000 <= MostStretch * natural)
        {
            return Stretched(Exact(target, natural));
        }

        if (TempoMatch.Pick(queued.Where(track => track.Id != playing.Id), target) is { } near)
        {
            Rate = Within(target, TempoMatch.Effective(near.Bpm, target));
            return new TempoStep(TempoMove.Crossfade, Rate, near.Id);
        }

        return natural > 0 ? Stretched(Within(target, natural)) : TempoStep.Hold;
    }

    private TempoStep Stretched(int rate)
    {
        if (rate == Rate)
        {
            return TempoStep.Hold;
        }
        Rate = rate;
        return new TempoStep(TempoMove.Stretch, rate, null);
    }

    private static int Exact(int target, int natural) => (int)Math.Round(Recorded * (double)target / natural, MidpointRounding.AwayFromZero);

    private static int Within(int target, int natural) => Math.Clamp(Exact(target, natural), Recorded - MostStretch, Recorded + MostStretch);
}
