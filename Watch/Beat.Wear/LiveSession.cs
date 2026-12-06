using Android.OS;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The session under way (P14 D3, D4): today's workout, its run, its heart and its readings, in memory only, from Start until
/// Done. Today's screen sends the owner back to it while it lasts. A process that dies mid-session loses it: only a finished
/// session is written down (<see cref="PendingSessions"/>), and the session screen keeps the screen on so the platform has less
/// reason to; the exercise it left running in Health Services is ended the next time Today opens.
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

    /// <summary>The finished session as it goes to Constitution: its sets, heart, cadence, Ease off marks and distance.</summary>
    public BeatSession Record() =>
        SessionRecord.Build(Id, Workout, Run.Started!.Value, Run.Ended!.Value, Run.How, Run.Done, Pulse.Heart, Readings.CadenceSeries, Pulse.EaseOffs, Readings.Metres);
}
