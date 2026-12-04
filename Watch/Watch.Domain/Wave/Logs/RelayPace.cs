namespace Watch.Domain.Wave.Logs;

/// <summary>
/// How often the player's own talk with Score carries the wrist's log too (P14 C5, the gap C4 left): at most one batch every
/// <see cref="Every"/>, and only with lines held, so a busy player doesn't send a batch with every report. A clock that went back
/// sends again rather than waiting for ever.
/// </summary>
public static class RelayPace
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    public static bool Due(int held, DateTimeOffset? last, DateTimeOffset now) =>
        held > 0 && (last is not { } sent || now < sent || now - sent >= Every);
}
