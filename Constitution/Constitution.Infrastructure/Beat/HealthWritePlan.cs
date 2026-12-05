using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>What one Health Connect write came to.</summary>
public enum BeatHealthWrite
{
    Written,

    /// <summary>A write permission not granted.</summary>
    Denied,

    /// <summary>No Health Connect on this phone.</summary>
    Unsupported,

    /// <summary>Anything else; the session stays waiting and is tried again with the next.</summary>
    Failed,
}

/// <summary>A heart rate at an instant.</summary>
public sealed record HeartSample(DateTimeOffset At, int Bpm);

/// <summary>Steps a minute at an instant.</summary>
public sealed record CadenceSample(DateTimeOffset At, int PerMinute);

/// <summary>
/// The Health Connect records one session becomes (A66): the exercise session, its heart rate, its distance and its step cadence,
/// each named by the wrist's own id and the part (<see cref="ClientId"/>), so a write repeated is the same record again.
/// </summary>
public sealed record BeatHealthRecords(
    string Session,
    int ExerciseType,
    DateTimeOffset Start,
    DateTimeOffset End,
    IReadOnlyList<HeartSample> Heart,
    int? Metres,
    IReadOnlyList<CadenceSample> Cadence)
{
    /// <summary>The client record id of one part (<see cref="HealthWritePlan.Parts"/>).</summary>
    public string ClientId(string part) => $"{Session}-{part.ToLowerInvariant()}";
}

/// <summary>Writes one session's records to this phone's Health Connect. It answers, never throws: a failure is its kind.</summary>
public interface IBeatHealthWriter
{
    Task<BeatHealthWrite> WriteAsync(BeatHealthRecords records, CancellationToken cancellationToken);
}

/// <summary>
/// The records a session from the wrist becomes. Pure. The exercise types are the platform's numbers
/// (<c>ExerciseSessionType</c>, read out of Mono.Android's metadata); distance is written for a kind that goes somewhere and has
/// any, and step cadence only for the kinds on foot (Health Connect's cadence record is steps, not strokes or turns).
/// </summary>
public static class HealthWritePlan
{
    public const int Biking = 4;

    public const int Running = 33;

    public const int RunningTreadmill = 34;

    public const int StrengthTraining = 45;

    public const int Stretching = 46;

    public const int Walking = 53;

    public const int OtherWorkout = 58;

    public const int RowingMachine = 61;

    /// <summary>The parts a session is written as, in order.</summary>
    public static readonly IReadOnlyList<string> Parts = ["Session", "Heart", "Distance", "Cadence"];

    /// <summary>The records, or null for a session with no length (nothing to write).</summary>
    public static BeatHealthRecords? For(BeatSession session, BeatKind? kind)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.End <= session.Start)
        {
            return null;
        }

        var heart = session.Heart
            .Select(point => new HeartSample(session.Start + point.At, point.Bpm))
            .Where(sample => sample.At <= session.End)
            .ToList();
        var onFoot = kind is BeatKind.Run or BeatKind.Walk or BeatKind.Treadmill;
        var cadence = onFoot
            ? session.Cadence.Select(point => new CadenceSample(session.Start + point.At, point.PerMinute)).Where(sample => sample.At <= session.End).ToList()
            : [];
        int? metres = session.Metres > 0 && kind is not (BeatKind.Strength or BeatKind.Mobility) ? session.Metres : null;
        return new BeatHealthRecords(session.Id, TypeOf(kind), session.Start, session.End, heart, metres, cadence);
    }

    private static int TypeOf(BeatKind? kind) => kind switch
    {
        BeatKind.Strength => StrengthTraining,
        BeatKind.Run => Running,
        BeatKind.Walk => Walking,
        BeatKind.Treadmill => RunningTreadmill,
        BeatKind.Cycle => Biking,
        BeatKind.Row => RowingMachine,
        BeatKind.Mobility => Stretching,
        _ => OtherWorkout,
    };
}
