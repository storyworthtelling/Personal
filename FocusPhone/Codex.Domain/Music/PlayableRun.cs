namespace Codex.Domain.Music;

/// <summary>
/// How much of a long list goes to the player at once. A tap on one of twenty thousand songs used to hand over all of them,
/// and the player tells everything listening to it about its whole list at each change.
/// </summary>
public static class PlayableRun
{
    /// <summary>Two or three days of music.</summary>
    public const int Most = 1000;

    private const int Behind = 100;

    /// <summary>The list and place to play: whole when it is short enough, else the songs from a little before this one on.</summary>
    public static (IReadOnlyList<Track> Tracks, int Index) Around(IReadOnlyList<Track> tracks, int index)
    {
        if (tracks.Count <= Most)
        {
            return (tracks, index);
        }

        var from = Math.Clamp(index - Behind, 0, tracks.Count - Most);
        return ([.. tracks.Skip(from).Take(Most)], index - from);
    }
}
