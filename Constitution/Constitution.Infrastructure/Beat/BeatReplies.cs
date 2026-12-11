namespace Constitution.Infrastructure.Beat;

/// <summary>
/// How long Constitution waits on the wrist's behalf (P14 D2), as Score's <c>WaveReplies</c> does for Wave: a message's whole turn,
/// the wait for the one before it, Health Connect's write, and the one send of the answer. Chosen, not measured. An answer that does
/// not land is counted and dropped, never queued: the wrist asks again, and a session stays on the watch until it hears kept.
/// </summary>
public sealed class BeatReplies
{
    /// <summary>The most a message from the wrist may take, from the listener's point of view.</summary>
    public static readonly TimeSpan TurnWait = TimeSpan.FromSeconds(45);

    /// <summary>The most a message waits for the one before it.</summary>
    public static readonly TimeSpan GateWait = TimeSpan.FromSeconds(15);

    /// <summary>The most Health Connect is waited for, per session written.</summary>
    public static readonly TimeSpan HealthWait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The most today's calendars are waited for when judging whether the person is away at dinner (P14 E2): one day's read of the
    /// household's calendars, inside the wrist's dinner check. Past it the evening is unread and no card is shown.
    /// </summary>
    public static readonly TimeSpan CalendarWait = TimeSpan.FromSeconds(5);

    /// <summary>The most the one send of an answer is waited for.</summary>
    public static readonly TimeSpan ReplyWait = TimeSpan.FromSeconds(10);

    private int missed;

    /// <summary>An answer that did not land: the count so far, for the log.</summary>
    public int Missed() => Interlocked.Increment(ref missed);

    /// <summary>An answer that landed: the count starts again.</summary>
    public void Landed() => Interlocked.Exchange(ref missed, 0);
}
