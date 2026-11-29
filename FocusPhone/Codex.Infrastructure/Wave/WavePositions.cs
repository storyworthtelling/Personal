using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// What Score's player holds as the wrist asks (P14 C2): the item by its media id (null when nothing is loaded), how far
/// in, how long it is (zero when not known), whether it plays, at what speed, and the phone's music volume (0 to 100).
/// </summary>
public sealed record PlayerState(string? MediaId, TimeSpan Position, TimeSpan Duration, bool Playing, float Speed, int Volume);

/// <summary>
/// The phone's end of the position reports (A20, P14 C2): Score says what its player is doing when the wrist asks, as one
/// more of the run of reports (<see cref="WavePosition.Seq"/>), and holds the newest it has sent or heard, with when it
/// was heard by the phone's own clock, so a move to the phone takes the wrist's playback up where it is now. In memory
/// only: a report is a moment, and the next one replaces it.
/// </summary>
public sealed class PositionBook
{
    private readonly object gate = new();
    private WavePosition? held;
    private DateTimeOffset heldAt;

    /// <summary>The newest report sent or heard, or null.</summary>
    public WavePosition? Held
    {
        get
        {
            lock (gate)
            {
                return held;
            }
        }
    }

    /// <summary>When <see cref="Held"/> was made or heard, by this phone's clock.</summary>
    public DateTimeOffset HeldAt
    {
        get
        {
            lock (gate)
            {
                return heldAt;
            }
        }
    }

    /// <summary>Score's report of <paramref name="state"/>: one past the newest held, made now, and held.</summary>
    public WavePosition Report(PlayerState? state, WaveLibrary library, DateTimeOffset now)
    {
        lock (gate)
        {
            var report = new WavePosition(WavePositions.Now(state, library), PlaybackOwner.NextSeq(held), now);
            held = report;
            heldAt = now;
            return report;
        }
    }

    /// <summary>A report heard from the wrist: held when it is newer (<see cref="PlaybackOwner.IsNewer"/>). True when it was.</summary>
    public bool Heard(WavePosition heard, DateTimeOffset now)
    {
        lock (gate)
        {
            if (held is not null && !PlaybackOwner.IsNewer(held, heard))
            {
                return false;
            }
            held = heard;
            heldAt = now;
            return true;
        }
    }

    /// <summary>What the wrist last said it plays, and how long ago that was heard; null when the newest report is not the watch's.</summary>
    public (NowPlaying Now, TimeSpan HeardAgo)? Wrist(DateTimeOffset now)
    {
        lock (gate)
        {
            return held?.Now is { Player: WaveSide.Watch } playing ? (playing, now - heldAt) : null;
        }
    }
}

/// <summary>The phone's player as the wire carries it.</summary>
public static class WavePositions
{
    /// <summary>What the phone plays, or null when nothing is loaded or the item is not one the wrist's library holds.</summary>
    public static NowPlaying? Now(PlayerState? state, WaveLibrary library)
    {
        if (state is null || library.Item(state.MediaId) is not { } item)
        {
            return null;
        }
        return new NowPlaying(
            WaveSide.Phone, item.Medium, item.Id, Clamp(state.Position), state.Playing, WaveSettingsRelay.Rate(state.Speed),
            Math.Clamp(state.Volume, 0, WaveLimits.Loudest));
    }

    private static TimeSpan Clamp(TimeSpan position) =>
        position < TimeSpan.Zero ? TimeSpan.Zero
        : position > WaveLimits.Length ? WaveLimits.Length
        : TimeSpan.FromMilliseconds(Math.Floor(position.TotalMilliseconds));
}
