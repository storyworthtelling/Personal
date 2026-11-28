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
}
