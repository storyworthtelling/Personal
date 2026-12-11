namespace Watch.Domain.Beat;

/// <summary>
/// A message on one of Beat's contracts (plan §2.5, P14 E7 and E8, chunk D1): Constitution on the phone and Beat on the watch,
/// over the Data Layer. Each knows the path it travels on; <see cref="BeatCodec"/> writes every one with an integer <c>v</c>
/// and refuses one it cannot read. Two Body rules hold on the wire (A24, A29): <c>beat/today</c> carries the zone limits as
/// heart rates and nothing they were worked out from (no birthdate, no age), and the only Body values that travel at all are
/// the finished session's, on <c>beat/session</c>, watch to phone. The log lines (<see cref="BeatLogLines"/>) carry none of it.
/// </summary>
public abstract record BeatMessage
{
    /// <summary>The Data Layer path this message travels on (<see cref="WatchIdentity"/>).</summary>
    public abstract string Path { get; }
}

/// <summary>What a session is, on the watch: what Beat records and how it words it.</summary>
public enum BeatKind
{
    Strength,
    Run,
    Walk,
    Treadmill,
    Cycle,
    Row,
    Mobility,
}

/// <summary>What the morning did to today's plan (A25): nothing, a swap from another kind, or a skip.</summary>
public enum ChangeKind
{
    None,
    Swapped,
    Skipped,
}

/// <summary>The morning's change and the kind it changed from; <see cref="From"/> is null exactly when nothing changed.</summary>
public sealed record MorningChange(ChangeKind What, BeatKind? From)
{
    public static readonly MorningChange None = new(ChangeKind.None, null);
}

// ---- beat/today ----

/// <summary>Beat asking for today's session (on opening, and at the morning's turn).</summary>
public sealed record TodayAsk : BeatMessage
{
    public override string Path => WatchIdentity.BeatTodayPath;
}

/// <summary>
/// The heart rates the zones start at (A24): five floors, zone 1's to zone 5's, rising, and the maximum, above them all.
/// Worked out on the phone from history and the birthdate on the household roster, which Foreword owns and both phones read
/// (W-8.1.3; release D fix round); only these numbers travel, so
/// nothing here says, or could say, how old anyone is.
/// </summary>
public sealed record ZoneLimits(IReadOnlyList<int> Floors, int Maximum)
{
    /// <summary>The floor of a zone, 1 to 5.</summary>
    public int Floor(int zone) => Floors[zone - 1];

    public bool Equals(ZoneLimits? other) => other is not null && Maximum == other.Maximum && Floors.SequenceEqual(other.Floors);

    public override int GetHashCode() => HashCode.Combine(Maximum, Floors.Count > 0 ? Floors[0] : 0);
}

/// <summary>
/// One exercise of today's session (A26): its name as the plan gives it, its sets and reps (reps 0 for one held or run for
/// <paramref name="Length"/>), the rest after each set, and the tempo band the music keeps to (A85; 0 and 0 for none).
/// </summary>
public sealed record BeatExercise(string Name, int Sets, int Reps, TimeSpan Length, TimeSpan Rest, int TempoLow, int TempoHigh);

/// <summary>
/// Today's session (A25, A26): its id (<see cref="BeatIds.Workout"/>), its kind, its target length and zone, the zone limits
/// (null when the phone has none to give: no birthdate and too little history, P14 D2, so Ease off stays quiet) and the
/// exercises in order. Beat words its title from the kind; the plan stays on the phone and the tablet (A25).
/// </summary>
public sealed record BeatWorkout(string Id, BeatKind Kind, TimeSpan Length, int Zone, ZoneLimits? Limits, IReadOnlyList<BeatExercise> Exercises)
{
    public bool Equals(BeatWorkout? other) =>
        other is not null && Id == other.Id && Kind == other.Kind && Length == other.Length && Zone == other.Zone
        && Equals(Limits, other.Limits) && Exercises.SequenceEqual(other.Exercises);

    public override int GetHashCode() => HashCode.Combine(Id, Kind, Length, Zone);
}

/// <summary>
/// Constitution's answer, and its word at the morning's turn: the day, today's session (null on a rest day or a skipped one)
/// and what the morning changed (A25: "Swapped from a run"). Release D's shape exactly: the dinner hour has its own path
/// (<see cref="DinnerTonight"/>), since a release-D watch refuses a today carrying a field it doesn't know.
/// </summary>
public sealed record BeatToday(DateOnly Day, BeatWorkout? Workout, MorningChange Change) : BeatMessage
{
    public override string Path => WatchIdentity.BeatTodayPath;
}

// ---- beat/dinner (release E fix round) ----

/// <summary>How the phone judged the person for tonight's dinner hour: home, away, or it couldn't tell (a calendar it couldn't read).</summary>
public enum DinnerPresence
{
    Home,
    Away,
    Unknown,
}

/// <summary>
/// The household's dinner hour, as the wrist needs it for the eating-out card (P14 E2, W-9.1.3, A28): when it starts on the clock
/// (whole minutes), how long it lasts (ending by midnight), and how the phone judged the person for it tonight. Nothing says where,
/// or why: the judgement is the phone's (<c>DinnerAway</c>), from tonight's planned dinner and the person's calendars, never a location.
/// </summary>
public sealed record BeatDinner(TimeOnly At, TimeSpan Length, DinnerPresence Away);

/// <summary>Beat asking for tonight's dinner hour: after today's answer, at the hour's alarm, and after a restart or an update.</summary>
public sealed record DinnerAsk : BeatMessage
{
    public override string Path => WatchIdentity.BeatDinnerPath;
}

/// <summary>
/// Constitution's answer on <c>beat/dinner</c>: tonight's dinner hour and the judgement (<see cref="Dinner"/>), or none. With no
/// hour, <see cref="Unread"/> says which none: false, the household gave no hour (the wrist lets its alarm go); true, the phone
/// couldn't tell even the hour (a gather that failed), so the wrist keeps the hour it had and asks again while it lasts.
/// </summary>
public sealed record DinnerTonight(BeatDinner? Dinner, bool Unread = false) : BeatMessage
{
    public override string Path => WatchIdentity.BeatDinnerPath;
}

// ---- beat/session ----

/// <summary>How a session ended: every set done, or stopped early by the owner.</summary>
public enum SessionEnd
{
    Done,
    Stopped,
}

/// <summary>Why Beat said "Ease off" (A24).</summary>
public enum EaseOffReason
{
    /// <summary>Above the maximum for longer than <see cref="ExertionWatch.AboveFor"/>.</summary>
    AboveMaximum,

    /// <summary>The heart not coming down in a rest.</summary>
    NotRecovering,
}

/// <summary>A heart rate, so long into the session (whole seconds).</summary>
public sealed record HeartPoint(TimeSpan At, int Bpm);

/// <summary>Steps (or strokes, or turns) a minute, so long into the session.</summary>
public sealed record CadencePoint(TimeSpan At, int PerMinute);

/// <summary>One set done: today's exercise by its place (from 0), which set (from 1), its reps and when it was done.</summary>
public sealed record SetDone(int Exercise, int Set, int Reps, TimeSpan At);

/// <summary>When Beat said "Ease off", and why (for the digest, A24).</summary>
public sealed record EaseOffMark(TimeSpan At, EaseOffReason Why);

/// <summary>
/// The finished session, watch to phone (A29, W-8.1.1): the wrist's own id for it (held until <see cref="SessionKept"/>
/// answers it), the workout it recorded, when it began and ended and how, the heart-rate and cadence series, the distance
/// in metres (no route is ever kept, A23), the sets done and the Ease off moments. It carries Body values by design: it is
/// one of the two named paths a Body value may travel (plan §2.5), and it goes to the person's own phone only.
/// </summary>
public sealed record BeatSession(
    string Id,
    string Workout,
    DateTimeOffset Start,
    DateTimeOffset End,
    SessionEnd Ended,
    IReadOnlyList<HeartPoint> Heart,
    IReadOnlyList<CadencePoint> Cadence,
    int Metres,
    IReadOnlyList<SetDone> Sets,
    IReadOnlyList<EaseOffMark> EaseOffs) : BeatMessage
{
    public override string Path => WatchIdentity.BeatSessionPath;

    public bool Equals(BeatSession? other) =>
        other is not null && Id == other.Id && Workout == other.Workout && Start == other.Start && End == other.End && Ended == other.Ended
        && Metres == other.Metres && Heart.SequenceEqual(other.Heart) && Cadence.SequenceEqual(other.Cadence)
        && Sets.SequenceEqual(other.Sets) && EaseOffs.SequenceEqual(other.EaseOffs);

    public override int GetHashCode() => HashCode.Combine(Id, Workout, Start, End);
}

/// <summary>Constitution's answer: the session is in its store, so the watch may let it go (A29). Nothing else lets it go.</summary>
public sealed record SessionKept(string Id) : BeatMessage
{
    public override string Path => WatchIdentity.BeatSessionPath;
}
