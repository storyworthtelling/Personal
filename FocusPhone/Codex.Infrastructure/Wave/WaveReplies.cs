namespace Codex.Infrastructure.Wave;

/// <summary>
/// The phone's waits for a message from the wrist on Wave's paths (P14 C2, after <see cref="KeyReplies"/> and Post's
/// <c>DashReplies</c>): the whole turn, the one-at-a-time gate, a call onto the player's own thread, reading and
/// shrinking a picture, and the one answer; and how long a read of the library is reused across pages. Chosen, not
/// measured. An answer that does not land is dropped and counted, never queued or tried again: the wrist asks again.
/// </summary>
public sealed class WaveReplies
{
    /// <summary>The whole of one message: waiting its turn, carrying it out, and answering.</summary>
    public static readonly TimeSpan TurnWait = TimeSpan.FromSeconds(45);

    /// <summary>How long a message waits for the one before it before it is dropped as busy.</summary>
    public static readonly TimeSpan GateWait = TimeSpan.FromSeconds(15);

    /// <summary>How long a call onto the player's thread (what it holds, a control, a start) is waited for.</summary>
    public static readonly TimeSpan PlayerWait = TimeSpan.FromSeconds(5);

    /// <summary>How long binding Score's playback service for a start, when it isn't running, is waited for (fix round, finding 4).</summary>
    public static readonly TimeSpan ConnectWait = TimeSpan.FromSeconds(8);

    /// <summary>How long that bind is held after the start, so the playing service is in the foreground before it goes.</summary>
    public static readonly TimeSpan ConnectHold = TimeSpan.FromSeconds(10);

    /// <summary>How long reading and shrinking a picture is waited for.</summary>
    public static readonly TimeSpan ArtWait = TimeSpan.FromSeconds(10);

    /// <summary>How long the one answer to the wrist is waited for.</summary>
    public static readonly TimeSpan ReplyWait = TimeSpan.FromSeconds(10);

    /// <summary>How long one read of the library serves the pages asked after it: an edition holds still while the wrist gathers.</summary>
    public static readonly TimeSpan LibraryLife = TimeSpan.FromMinutes(1);

    private int missed;

    /// <summary>An answer the wrist did not take; the count since the last one that landed.</summary>
    public int Missed() => Interlocked.Increment(ref missed);

    /// <summary>An answer landed: the count starts again.</summary>
    public void Landed() => Interlocked.Exchange(ref missed, 0);

    /// <summary>Whether a library read at <paramref name="readAt"/> still serves an ask at <paramref name="now"/>.</summary>
    public static bool Fresh(DateTimeOffset readAt, DateTimeOffset now) => now >= readAt && now - readAt < LibraryLife;
}
