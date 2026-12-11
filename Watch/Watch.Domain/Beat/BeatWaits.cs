namespace Watch.Domain.Beat;

/// <summary>
/// How long the wrist waits on each step of Beat's exchange (P14 D3): Play services' record of which phone carries
/// Constitution, one message handed over, today's answer (one read of the saved week, P14 D2), and a session's kept answer,
/// which comes only once Constitution has stored it. Chosen, not measured, beside Dash's own waits.
/// </summary>
public static class BeatWaits
{
    public static readonly TimeSpan Find = TimeSpan.FromSeconds(5);

    public static readonly TimeSpan Deliver = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan Today = TimeSpan.FromSeconds(20);

    public static readonly TimeSpan Kept = TimeSpan.FromSeconds(30);

    /// <summary>
    /// The whole of the dinner hour's check (P14 E2): finding the phone, asking and its answer, inside a receiver's short life. A
    /// check past it is a silent phone, asked again after <see cref="DinnerCard.Retry"/> while the hour lasts.
    /// </summary>
    public static readonly TimeSpan DinnerCheck = TimeSpan.FromSeconds(9);

    /// <summary>
    /// One Health Services call (P14 D4): what the watch can measure, the exercise in progress, a start, an end, the callback's
    /// clearing. Local to the watch, so short; a call past it is given up and the session runs on without readings.
    /// </summary>
    public static readonly TimeSpan Health = TimeSpan.FromSeconds(10);

    /// <summary>How often the session screen looks at the clock: the rest's ring and its end, a quarter of a second late at most.</summary>
    public static readonly TimeSpan Ticker = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// How long a session's service, stopping before Done, waits for its last checkpoint to be sealed and written down (release D
    /// fix round, part 2): on the main thread, so short; one that takes longer finishes on its own if the process lives.
    /// </summary>
    public static readonly TimeSpan Checkpoint = TimeSpan.FromSeconds(2);
}
