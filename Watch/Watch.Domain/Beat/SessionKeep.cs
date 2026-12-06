namespace Watch.Domain.Beat;

/// <summary>
/// The rules of the session's foreground service (release D fix round, part 2), which holds the live session while its screen
/// comes and goes. Pure.
/// </summary>
public static class SessionKeep
{
    /// <summary>The least time a set waits for its tap before Do Not Disturb is put back (<see cref="SetIdle"/>).</summary>
    public static readonly TimeSpan IdleAfter = TimeSpan.FromMinutes(20);

    /// <summary>How often the service looks at the clock while nobody watches the screen.</summary>
    public static readonly TimeSpan Unwatched = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Whether the platform lets a service of type health be foreground: it asks that the heart or activity recognition be
    /// granted first. Without either the session runs on, as a service the platform may stop.
    /// </summary>
    public static bool CanBeForeground(bool heart, bool steps) => heart || steps;

    /// <summary>How often the service looks at the clock: as often as the screen draws while it is watched, else once a second.</summary>
    public static TimeSpan Ticker(bool watched) => watched ? BeatWaits.Ticker : Unwatched;

    /// <summary>
    /// Whether a set has waited so long for its tap that the owner has left it (a session abandoned mid-set): <see cref="IdleAfter"/>,
    /// or twice the set's own length when that is longer (a run is one set as long as the run). Do Not Disturb is then put back,
    /// and the session runs on.
    /// </summary>
    public static bool SetIdle(BeatExercise exercise, TimeSpan inSet)
    {
        ArgumentNullException.ThrowIfNull(exercise);
        var twice = exercise.Length + exercise.Length;
        return inSet >= (twice > IdleAfter ? twice : IdleAfter);
    }

    /// <summary>Whether a session has run as long as the longest the contract carries: it is ended as stopped.</summary>
    public static bool Overdue(TimeSpan elapsed) => elapsed >= BeatLimits.Session;
}

/// <summary>What Today does as it comes back.</summary>
/// <param name="OpenSession">Hand the owner back to the session screen.</param>
/// <param name="QuietInSet">What Do Not Disturb should be told: in a set (held), or not (put back if Beat held it).</param>
/// <param name="EndStale">A live session no service keeps: ended here; its checkpoint is handed back.</param>
public sealed record TodayStep(bool OpenSession, bool QuietInSet, bool EndStale);

/// <summary>
/// Today's screen coming back (release D fix round, part 2). It used to skip Do Not Disturb altogether while a session was live,
/// so a session whose screen and service were gone left priority mode on. Now Do Not Disturb is always told: held only while the
/// service keeps a session in a set it holds quiet for, put back otherwise. Pure.
/// </summary>
public static class TodayResume
{
    /// <param name="live">A session is live in this process.</param>
    /// <param name="kept">The session's service keeps it (asked to start, or running).</param>
    /// <param name="holdsQuiet">The live session is in a set and holds Do Not Disturb for it.</param>
    public static TodayStep Decide(bool live, bool kept, bool holdsQuiet) =>
        live && kept ? new TodayStep(true, holdsQuiet, false) : new TodayStep(false, false, live);
}
