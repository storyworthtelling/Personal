using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The session under way (P14 D3): today's workout, its run and its heart, in memory only, from Start until Done. Today's
/// screen sends the owner back to it while it lasts. A process that dies mid-session loses it: only a finished session is
/// written down (<see cref="PendingSessions"/>), and the session screen keeps the screen on so the platform has less reason to.
/// </summary>
internal sealed class LiveSession
{
    private LiveSession(BeatWorkout workout)
    {
        Id = SessionRecord.NewId(Guid.NewGuid());
        Workout = workout;
        Run = new SessionRun(workout);
        Pulse = new SessionPulse(workout.Limits);
    }

    public static LiveSession? Current { get; private set; }

    public string Id { get; }

    public BeatWorkout Workout { get; }

    public SessionRun Run { get; }

    public SessionPulse Pulse { get; }

    /// <summary>Start was tapped: a new session, started now.</summary>
    public static LiveSession Begin(BeatWorkout workout, DateTimeOffset now)
    {
        var session = new LiveSession(workout);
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

    /// <summary>Seconds since Start, which the heart's watch counts in.</summary>
    public TimeSpan Since(DateTimeOffset now) => Run.Started is { } started && now > started ? now - started : TimeSpan.Zero;

    /// <summary>The finished session as it goes to Constitution. Heart and cadence come with Health Services (D4).</summary>
    public BeatSession Record() =>
        SessionRecord.Build(Id, Workout, Run.Started!.Value, Run.Ended!.Value, Run.How, Run.Done, Pulse.Heart, [], Pulse.EaseOffs, 0);
}
