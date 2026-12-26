namespace Codex.Domain.Music;

/// <summary>
/// Where a seek asked of the TIDAL player goes: a track of its queue and a position in it. Media3 asks for track -1 when a
/// skip has nowhere to go, and for a large negative position when it means the track's beginning.
/// </summary>
public readonly record struct TidalSeek(int Track, long PositionMs, bool ChangesTrack)
{
    /// <summary>A seek that does nothing.</summary>
    public static readonly TidalSeek Nowhere = new(-1, 0, ChangesTrack: false);

    public static TidalSeek To(int track, long positionMs, int current, int count) =>
        track < 0 || track >= count ? Nowhere : new(track, Math.Max(0, positionMs), track != current);

    /// <summary>The track after the one that ended, or null once the queue has run out.</summary>
    public static int? AfterEnd(int current, int count) => current + 1 < count ? current + 1 : null;
}
