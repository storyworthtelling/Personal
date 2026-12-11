using Watch.Domain.Updates;

namespace Watch.Domain.Beat;

/// <summary>Which end of Beat's contracts reads a message.</summary>
public enum BeatEnd
{
    Constitution,
    Beat,
}

/// <summary>What one end did with a message, or what went missing.</summary>
public enum BeatOutcome
{
    /// <summary>Today's session was answered.</summary>
    Answered,

    /// <summary>A recorded session was kept on the phone, or the watch let one go on that word.</summary>
    Kept,

    /// <summary>A recorded session is still held on the watch, waiting for the phone to keep it.</summary>
    Held,

    /// <summary>An answer the other side did not take: dropped and counted.</summary>
    Unreached,

    /// <summary>The wrist found no phone carrying Constitution within reach.</summary>
    NoPhone,

    /// <summary>The wrist asked and the phone did not answer within its wait.</summary>
    NoAnswer,

    /// <summary>The phone's saved week could not be read, so today was not answered (P14 D2): the wrist asks again.</summary>
    NoPlan,

    /// <summary>
    /// Nobody is marked as the person this phone delivers for (P14 E3: her phone before its setup), so there is no week to read and
    /// today was not answered: the fix is a setup step, not a damaged file.
    /// </summary>
    NoOwner,

    /// <summary>A recorded session the phone had already kept, answered <c>kept</c> again and written nowhere twice (P14 D2).</summary>
    AlreadyKept,

    /// <summary>A recorded session the phone's store would not take: not answered, so the wrist holds it and sends it again.</summary>
    NotKept,

    /// <summary>Kept sessions written to this phone's Health Connect (A66), counted.</summary>
    HealthWritten,

    /// <summary>Health Connect refused the write: a write permission not granted.</summary>
    HealthDenied,

    /// <summary>This phone has no Health Connect to write to.</summary>
    HealthUnsupported,

    /// <summary>Health Connect's write failed for another reason; the session stays waiting to be written.</summary>
    HealthFailed,
}

/// <summary>
/// How the phone judged tonight's dinner for the eating-out card (P14 E2, W-9.1.3, A28): no hour given by the household, home,
/// eating out by tonight's plan, something on the person's calendars across the dinner hour, a calendar it couldn't read, or a gather
/// that failed (both "unknown" on the wire: no card, since a guess would be a card on an evening at home, and the wrist asks again
/// while the hour lasts).
/// </summary>
public enum DinnerJudgement
{
    NoHour,
    Home,
    EatingOut,
    OnTheCalendar,
    CalendarUnread,

    /// <summary>
    /// Reading the setup, tonight's week or the calendars failed (release E fix round): answered "couldn't tell", with the hour when
    /// it was read; the failure is logged by its shape beside it.
    /// </summary>
    Failed,
}

/// <summary>What happened on the wrist itself (P14 D3), said by a word and a count.</summary>
public enum BeatWristEvent
{
    /// <summary>Sessions held on the watch, waiting for Constitution to keep them.</summary>
    HeldOnWatch,

    /// <summary>Held sessions tried again.</summary>
    Retried,

    /// <summary>Held sessions let go unsent, past the most a watch holds.</summary>
    LetGo,

    /// <summary>A held session that would not open (its key gone, or the file damaged): let go.</summary>
    Unopenable,

    /// <summary>A held session that didn't open this time for a reason that may pass (the keystore busy or locked): kept, tried later.</summary>
    NotOpenedYet,

    /// <summary>A finished session that could not be sealed and written down: it is tried once from memory and then lost.</summary>
    NotSealed,

    /// <summary>A set began and Beat has no access to Do Not Disturb, so texts are not held.</summary>
    QuietNoAccess,

    /// <summary>Do Not Disturb turned to priority for a set.</summary>
    QuietHeld,

    /// <summary>Do Not Disturb put back after a set.</summary>
    QuietReleased,

    /// <summary>The owner changed Do Not Disturb during the set: theirs is left alone.</summary>
    QuietLeftAlone,

    /// <summary>The platform refused Do Not Disturb's change.</summary>
    QuietRefused,

    /// <summary>A rest ran out and its buzz was played.</summary>
    RestBuzzed,

    /// <summary>A rest ran out and the platform refused the buzz.</summary>
    RestNotBuzzed,

    /// <summary>Ease off was judged and its buzz played (P14 D4).</summary>
    EaseOffBuzzed,

    /// <summary>Ease off was judged and the platform refused the buzz; the words are still shown.</summary>
    EaseOffNotBuzzed,

    /// <summary>The beats told Wave in a session, counted at its end (P14 D4).</summary>
    TempoSent,

    /// <summary>A set left past <see cref="SessionKeep.SetIdle"/>: Do Not Disturb put back while the session runs on.</summary>
    QuietIdle,

    /// <summary>The session's service couldn't be foreground (no heart or steps granted, or the platform refused): it runs on.</summary>
    NotForeground,

    /// <summary>A live session's checkpoint couldn't be sealed and written down this time.</summary>
    CheckpointNotSealed,

    /// <summary>Checkpoints with no live session behind them handed back as stopped sessions, counted.</summary>
    Recovered,

    /// <summary>The session's service stopped before the session ended: checkpointed, and Do Not Disturb put back.</summary>
    Abandoned,

    /// <summary>A session that ran past the longest one, ended as stopped.</summary>
    Overdue,
}

/// <summary>What Health Services did (P14 D4), said by a word and a count. Never a reading.</summary>
public enum BeatHealthEvent
{
    /// <summary>Health Services isn't on this watch, or wouldn't say what it can measure.</summary>
    Unavailable,

    /// <summary>This watch doesn't offer the session's kind of exercise.</summary>
    TypeUnsupported,

    /// <summary>What the kind wants and the watch can't measure, counted.</summary>
    MetricUnsupported,

    /// <summary>The sensor permissions were asked on screen.</summary>
    SensorsAsked,

    /// <summary>Every permission the session needs was already held, or was given.</summary>
    SensorsAllowed,

    /// <summary>Heart rate's permission refused: the session runs without the heart.</summary>
    HeartRefused,

    /// <summary>Activity recognition refused on foot: the session runs without cadence.</summary>
    StepsRefused,

    /// <summary>The exercise started.</summary>
    Started,

    /// <summary>The exercise would not start: the session runs without readings.</summary>
    NotStarted,

    /// <summary>The exercise ended at Beat's word.</summary>
    Ended,

    /// <summary>The exercise would not end at Beat's word.</summary>
    NotEnded,

    /// <summary>The system ended the exercise for a reason it didn't name.</summary>
    EndedBySystem,

    /// <summary>The system ended it: a permission was taken away.</summary>
    EndedPermissionLost,

    /// <summary>The system ended it: a pause ran too long.</summary>
    EndedPauseExpired,

    /// <summary>The system ended it: no one was listening.</summary>
    EndedMissingListener,

    /// <summary>The system ended it: another app's exercise took its place.</summary>
    EndedSuperseded,

    /// <summary>No heart reading for a while (<see cref="SessionReadings.GapAfter"/>).</summary>
    ReadingGap,

    /// <summary>Heart readings came back after a gap.</summary>
    ReadingsBack,

    /// <summary>Health Services said the watch is off the wrist.</summary>
    OffBody,

    /// <summary>Health Services found the heart.</summary>
    HeartAvailable,

    /// <summary>Another app's exercise was running when the session started; Beat's takes its place.</summary>
    OtherAppExercising,

    /// <summary>An exercise of Beat's own left running (a process that died mid-session) was ended.</summary>
    LeftOverEnded,

    /// <summary>The readings' callback would not register.</summary>
    RegistrationFailed,
}

/// <summary>
/// Beat's log lines, for both ends: the contract and the outcome, a version, a count, an exception's type name, and never
/// anything from a message (the suite's contract rule, plan §2.5, §5): no exercise, no heart rate, no cadence, no distance,
/// no zone, no id. Every method takes a Beat path, checked against <see cref="WatchIdentity.BeatPaths"/>, so a payload
/// cannot be passed in its place, and a failure is written by its type alone, never its message.
/// </summary>
public static class BeatLogLines
{
    /// <summary>The contract's name for a path: <c>/beat/today</c> is <c>beat/today</c>.</summary>
    public static string Contract(string path) =>
        WatchIdentity.BeatPaths.Contains(path, StringComparer.Ordinal) ? path[1..] : throw new ArgumentException("Not one of Beat's paths.", nameof(path));

    public static string Receipt(string path, ContractRead<BeatMessage> read, BeatEnd reader)
    {
        var contract = Contract(path);
        return read.Refusal switch
        {
            ContractRefusal.None => $"CONTRACT {contract}: received v{read.Version}",
            ContractRefusal.Newer => $"CONTRACT {contract}: refused v{read.Version}, newer than {reader} reads",
            _ => $"CONTRACT {contract}: refused, unreadable",
        };
    }

    public static string Sent(string path)
    {
        var contract = Contract(path);
        return $"CONTRACT {contract}: sent v{BeatCodec.Version}";
    }

    /// <param name="failure">What stopped the send: only its type's name is written, never its message.</param>
    public static string NotSent(string path, Exception failure)
    {
        var contract = Contract(path);
        var typeName = failure.GetType().Name;
        return $"CONTRACT {contract}: not sent, {typeName}";
    }

    public static string Wrist(BeatWristEvent wristEvent, int count = 0) =>
        count > 0 ? $"BEAT wrist: {wristEvent} {count}" : $"BEAT wrist: {wristEvent}";

    public static string Health(BeatHealthEvent healthEvent, int count = 0) =>
        count > 0 ? $"BEAT health: {healthEvent} {count}" : $"BEAT health: {healthEvent}";

    /// <summary><c>beat/tempo</c> sent (P14 D4): the contract and the version, never the beat.</summary>
    public static string TempoSent()
    {
        var contract = WatchIdentity.BeatTempoContract;
        return $"CONTRACT {contract}: sent v{TempoCue.Version}";
    }

    public static string TempoNotSent(TempoSendOutcome outcome)
    {
        var contract = WatchIdentity.BeatTempoContract;
        return $"CONTRACT {contract}: not sent, {outcome}";
    }

    /// <param name="failure">What stopped the send: only its type's name is written, never its message.</param>
    public static string TempoNotSent(Exception failure)
    {
        var contract = WatchIdentity.BeatTempoContract;
        var typeName = failure.GetType().Name;
        return $"CONTRACT {contract}: not sent, {typeName}";
    }

    /// <summary>How the phone judged tonight's dinner for the eating-out card (P14 E2): a word, never the hour or a place.</summary>
    public static string Dinner(DinnerJudgement judgement) => $"BEAT beat/dinner: {judgement}";

    /// <summary>What the wrist did with the eating-out card at the dinner hour (P14 E2): a word, never the hour.</summary>
    public static string Dinner(DinnerVerdict verdict) => $"BEAT dinner: {verdict}";

    public static string Outcome(string path, BeatOutcome outcome, int count = 0)
    {
        var contract = Contract(path);
        return count > 0 ? $"BEAT {contract}: {outcome} {count}" : $"BEAT {contract}: {outcome}";
    }
}
