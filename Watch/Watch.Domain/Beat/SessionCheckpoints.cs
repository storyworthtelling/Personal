namespace Watch.Domain.Beat;

/// <summary>What to do with the live sessions' checkpoints found on the watch.</summary>
/// <param name="Promote">Checkpoints with no live session behind them: handed back as the stopped sessions they are.</param>
/// <param name="Discard">Checkpoints whose session was already written down whole, or that carry no session's name: let go.</param>
public sealed record CheckpointRecovery(IReadOnlyList<string> Promote, IReadOnlyList<string> Discard);

/// <summary>
/// The live session's checkpoints (release D fix round, part 2): a process that dies mid-session no longer loses it. Every
/// <see cref="Every"/>, and as the session's service stops, the session is sealed as it would stand were it stopped then
/// (<see cref="SessionRecord.Checkpoint"/>), under its own id. On the next open, a checkpoint with no live session behind it is
/// handed back as that stopped session; one whose session was written down whole already is let go. Because a checkpoint
/// carries the session's own id, a copy that slips through is answered <c>kept</c> by the phone's AlreadyKept and written
/// nowhere twice. Pure.
/// </summary>
public static class SessionCheckpoints
{
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    /// <summary>Whether a checkpoint is due: the first at once, then every <see cref="Every"/>; a clock that went back, at once.</summary>
    public static bool Due(DateTimeOffset? last, DateTimeOffset now) =>
        last is not { } before || now < before || now - before >= Every;

    /// <param name="held">The finished sessions written down, by id.</param>
    /// <param name="checkpoints">The checkpoints found, by id.</param>
    /// <param name="live">The session running now in this process, if any: its checkpoint is still its own.</param>
    public static CheckpointRecovery Recover(IReadOnlyList<string> held, IReadOnlyList<string> checkpoints, string? live)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(checkpoints);
        var promote = new List<string>();
        var discard = new List<string>();
        foreach (var id in checkpoints)
        {
            if (!BeatIds.IsAct(id) || held.Contains(id, StringComparer.Ordinal))
            {
                discard.Add(id);
            }
            else if (!string.Equals(id, live, StringComparison.Ordinal))
            {
                promote.Add(id);
            }
        }
        return new CheckpointRecovery(promote, discard);
    }
}
