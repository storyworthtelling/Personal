namespace Watch.Domain.Wave;

/// <summary>
/// How long Wave waits on Play services and the platform (P14 C1), as Dash's <c>DashWaits</c>: every call bounded, none on
/// the main thread. Chosen, not measured.
/// </summary>
public static class WaveWaits
{
    /// <summary>Finding the phone that carries Score, and the listener being in place.</summary>
    public static readonly TimeSpan Find = TimeSpan.FromSeconds(5);

    /// <summary>Handing the phone one message.</summary>
    public static readonly TimeSpan Deliver = TimeSpan.FromSeconds(10);

    /// <summary>The phone's answer to an ask for a token: past Score's own 45-second turn.</summary>
    public static readonly TimeSpan KeysAnswer = TimeSpan.FromSeconds(50);

    /// <summary>The watch's own account answering an ask for a token, with no screen.</summary>
    public static readonly TimeSpan AccountFetch = TimeSpan.FromSeconds(30);

    /// <summary>The owner answering a screen the check opened: the account picker or the consent screen.</summary>
    public static readonly TimeSpan Screen = TimeSpan.FromMinutes(3);

    /// <summary>Score's answer to a page, a queue, a position, the settings, a picture or a source (P14 C3).</summary>
    public static readonly TimeSpan Answer = TimeSpan.FromSeconds(20);

    /// <summary>Score's answer to a control: carried out on its player's thread first (C2's five seconds), behind its gate.</summary>
    public static readonly TimeSpan RemoteAnswer = TimeSpan.FromSeconds(30);

    /// <summary>How often Now playing asks the phone what it plays, while it is on screen and the watch is not the player.</summary>
    public static readonly TimeSpan PositionEvery = TimeSpan.FromSeconds(5);

    /// <summary>How often Now playing is drawn again, so the bright part moves on.</summary>
    public static readonly TimeSpan Redraw = TimeSpan.FromSeconds(1);

    /// <summary>The player's fetch: connecting, and each read.</summary>
    public static readonly TimeSpan Fetch = TimeSpan.FromSeconds(20);

    /// <summary>The player's fetch waiting for a token from the watch's account or the phone.</summary>
    public static readonly TimeSpan Token = TimeSpan.FromSeconds(20);

    /// <summary>The player's service coming up after the screen starts it.</summary>
    public static readonly TimeSpan PlayerReady = TimeSpan.FromSeconds(5);

    /// <summary>How long after the player's last change the tile is asked to be drawn again: a run of changes asks once (fix round, finding 7).</summary>
    public static readonly TimeSpan TileSettles = TimeSpan.FromSeconds(1);
}
