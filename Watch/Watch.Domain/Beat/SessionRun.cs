namespace Watch.Domain.Beat;

/// <summary>Where a session stands on the wrist.</summary>
public enum RunStep
{
    /// <summary>Today's session shown, waiting for Start (A25).</summary>
    Ready,

    /// <summary>A set under way: tap anywhere when it is done (A23).</summary>
    Set,

    /// <summary>A rest, its ring running down; texts arrive now (A26).</summary>
    Rest,

    /// <summary>Over: every set done, or stopped; it goes to the phone.</summary>
    Done,
}

/// <summary>
/// One session on the wrist (P14 D1, the pure half of W-7.1.2 and W-7.1.3): Ready, then each exercise's sets in order with
/// its rest after each, then Done. Start is the owner's tap (A25: no unplanned sessions); a tap ends a set (A23) or cuts a
/// rest short; a rest ends by itself when its time is up (the rest's own buzz, O4); the last set ends the session, and Stop
/// ends it early. It records each set done for <c>beat/session</c>, in seconds from the start. Pure: the clock is passed in.
/// </summary>
public sealed class SessionRun
{
    private readonly BeatWorkout workout;

    private readonly List<SetDone> done = [];

    private DateTimeOffset? restEnds;

    public SessionRun(BeatWorkout workout)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (workout.Exercises.Count == 0)
        {
            throw new ArgumentException("A session needs at least one exercise.", nameof(workout));
        }
        this.workout = workout;
    }

    public RunStep Step { get; private set; } = RunStep.Ready;

    /// <summary>The exercise in hand, by its place (from 0).</summary>
    public int Exercise { get; private set; }

    /// <summary>The set in hand, from 1.</summary>
    public int Set { get; private set; } = 1;

    /// <summary>When the owner tapped Start, or null before.</summary>
    public DateTimeOffset? Started { get; private set; }

    /// <summary>When it ended, or null before.</summary>
    public DateTimeOffset? Ended { get; private set; }

    public SessionEnd How { get; private set; } = SessionEnd.Done;

    /// <summary>The sets done, in order.</summary>
    public IReadOnlyList<SetDone> Done => done;

    /// <summary>Whether texts may come through now (A26): only in a rest, or before and after the session.</summary>
    public bool TextsComeThrough => Step != RunStep.Set;

    public void Start(DateTimeOffset now)
    {
        if (Step != RunStep.Ready)
        {
            return;
        }
        Started = now;
        Step = RunStep.Set;
    }

    /// <summary>A tap anywhere: the set is done, or the rest is cut short.</summary>
    public void Tap(DateTimeOffset now)
    {
        switch (Step)
        {
            case RunStep.Set:
                var exercise = workout.Exercises[Exercise];
                done.Add(new SetDone(Exercise, Set, exercise.Reps, Since(now)));
                if (Exercise == workout.Exercises.Count - 1 && Set == exercise.Sets)
                {
                    Finish(now, SessionEnd.Done);
                }
                else if (exercise.Rest > TimeSpan.Zero)
                {
                    Step = RunStep.Rest;
                    restEnds = now + exercise.Rest;
                }
                else
                {
                    Next();
                }
                break;
            case RunStep.Rest:
                Next();
                break;
        }
    }

    /// <summary>The clock moved; true exactly when a rest ran out now (its buzz).</summary>
    public bool Tick(DateTimeOffset now)
    {
        if (Step != RunStep.Rest || restEnds is not { } ends || now < ends)
        {
            return false;
        }
        Next();
        return true;
    }

    /// <summary>How long the rest in hand has left, or null outside a rest.</summary>
    public TimeSpan? RestLeft(DateTimeOffset now) =>
        Step == RunStep.Rest && restEnds is { } ends ? (ends > now ? ends - now : TimeSpan.Zero) : null;

    /// <summary>The owner stopped early.</summary>
    public void Stop(DateTimeOffset now)
    {
        if (Step is RunStep.Set or RunStep.Rest)
        {
            Finish(now, SessionEnd.Stopped);
        }
    }

    // The set after the one just done: the next of this exercise, else the first of the next.
    private void Next()
    {
        restEnds = null;
        Step = RunStep.Set;
        if (Set < workout.Exercises[Exercise].Sets)
        {
            Set++;
        }
        else
        {
            Exercise++;
            Set = 1;
        }
    }

    private void Finish(DateTimeOffset now, SessionEnd how)
    {
        restEnds = null;
        Step = RunStep.Done;
        Ended = now;
        How = how;
    }

    // Seconds from the start, never before it, in whole seconds as beat/session carries them.
    private TimeSpan Since(DateTimeOffset now)
    {
        var since = now - (Started ?? now);
        return since > TimeSpan.Zero ? TimeSpan.FromSeconds(Math.Floor(since.TotalSeconds)) : TimeSpan.Zero;
    }
}
