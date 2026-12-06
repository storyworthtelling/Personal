using Android.OS;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The session under way (P14 D3, D4): today's workout, its run, its heart and its readings, in memory, from Start until
/// Done. Today's screen sends the owner back to it while it lasts. Since the release D fix round, part 2, it is held by the
/// session's foreground service (<see cref="SessionService"/>), which does its live work, and checkpointed every minute
/// (<see cref="Checkpoint"/>, <see cref="PendingSessions.PutCheckpoint"/>), so a process that dies mid-session hands it back as
/// a stopped session the next time Beat opens; the exercise it left running in Health Services is ended then too.
/// </summary>
internal sealed class LiveSession
{
    // When Start was tapped, on the clock since boot: Health Services stamps its readings on that clock, and the rests are
    // counted on it too, so a reading and a rest's edge are measured alike.
    private readonly long startedBoot;

    private LiveSession(BeatWorkout workout, SensorTrouble trouble, bool heart, bool steps)
    {
        Id = SessionRecord.NewId(Guid.NewGuid());
        Workout = workout;
        Run = new SessionRun(workout);
        Pulse = new SessionPulse(workout.Limits);
        Trouble = trouble;

        // Both permissions' answers, not the one word that says what is missing (release D fix round): the heart refused keeps the
        // steps that were granted, and steps refused on foot leave distance out too.
        Allowed = HealthPlan.Allowed(workout.Kind, heart, steps);
        HeartAllowed = heart;
        StepsAllowed = steps;
        Readings = new SessionReadings(Pulse, Allowed);
        startedBoot = SystemClock.ElapsedRealtime();
    }

    public static LiveSession? Current { get; private set; }

    public string Id { get; }

    public BeatWorkout Workout { get; }

    public SessionRun Run { get; }

    public SessionPulse Pulse { get; }

    public SessionReadings Readings { get; }

    /// <summary>What the permissions allow Health Services to be asked for (<see cref="HealthPlan.Allowed"/>).</summary>
    public IReadOnlyList<HealthMetric> Allowed { get; }

    /// <summary>Whether the heart's permission was granted.</summary>
    public bool HeartAllowed { get; }

    /// <summary>Whether activity recognition was granted.</summary>
    public bool StepsAllowed { get; }

    /// <summary>When Start was tapped, on the clock since boot: the Ongoing Activity's stopwatch counts from it.</summary>
    public long StartedBoot => startedBoot;

    /// <summary>Until when Ease off is shown, as time since Start; null when it isn't.</summary>
    public TimeSpan? EaseOffUntil { get; set; }

    /// <summary>When the set under way began, as time since Start; null outside a set.</summary>
    public TimeSpan? SetBegan { get; set; }

    /// <summary>The set under way was left past <see cref="SessionKeep.SetIdle"/> and Do Not Disturb put back for it.</summary>
    public bool QuietIdle { get; set; }

    /// <summary>Whether the session is in a set it holds Do Not Disturb for.</summary>
    public bool HoldsQuiet => Run.Step == RunStep.Set && !QuietIdle;

    /// <summary>How the hand-back went once the session is done; null while it is under way or being sent.</summary>
    public HandBackResult? Outcome { get; set; }

    /// <summary>What the permissions left out, or what Health Services couldn't record: said under the session.</summary>
    public SensorTrouble Trouble { get; set; }

    /// <summary>The session's exercise in Health Services, once started; null without one.</summary>
    public HealthSession? Health { get; set; }

    /// <summary>Whether the screen has asked Health Services to start (once a session).</summary>
    public bool HealthAsked { get; set; }

    /// <summary>Tells Wave the beat, once a session's worth of outcomes logged.</summary>
    public TempoCourier Courier { get; } = new();

    /// <summary>When to tell Wave the beat again.</summary>
    public TempoPace Tempo { get; } = new();

    /// <summary>How many beats were told Wave, said at the end.</summary>
    public int TempoTold { get; set; }

    /// <summary>Start was tapped: a new session, started now, recording what the permissions allow.</summary>
    public static LiveSession Begin(BeatWorkout workout, DateTimeOffset now, bool heart, bool steps)
    {
        var session = new LiveSession(workout, HealthPlan.Trouble(workout.Kind, heart, steps), heart, steps);
        session.Run.Start(now);
        Current = session;
        return session;
    }

    /// <summary>The session is over and handed to <see cref="HandBack"/>.</summary>
    public static void End(LiveSession session)
    {
        if (ReferenceEquals(Current, session))
        {
            Current = null;
        }
    }

    /// <summary>Time since Start, on the clock since boot, which the heart's watch and the readings count in.</summary>
    public TimeSpan Elapsed() => SinceBoot(SystemClock.ElapsedRealtime());

    /// <summary>A moment on the clock since boot (a reading's stamp), as time since Start; never before it.</summary>
    public TimeSpan SinceBoot(long bootMilliseconds) => TimeSpan.FromMilliseconds(Math.Max(0, bootMilliseconds - startedBoot));

    /// <summary>The live session as it would stand were it stopped at <paramref name="now"/>: its checkpoint, under its own id.</summary>
    public BeatSession Checkpoint(DateTimeOffset now) =>
        SessionRecord.Checkpoint(Id, Workout, Run.Started!.Value, now, Run.Done, Pulse.Heart, Readings.CadenceSeries, Pulse.EaseOffs, Readings.Metres);

    /// <summary>The finished session as it goes to Constitution: its sets, heart, cadence, Ease off marks and distance.</summary>
    public BeatSession Record() =>
        SessionRecord.Build(Id, Workout, Run.Started!.Value, Run.Ended!.Value, Run.How, Run.Done, Pulse.Heart, Readings.CadenceSeries, Pulse.EaseOffs, Readings.Metres);
}
