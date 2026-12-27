namespace Codex.Domain.Audio;

/// <summary>Every known episode by its id, so a queue of hundreds is read without walking the whole list for each one.</summary>
public sealed class EpisodeIndex
{
    private readonly Dictionary<string, Episode> byId = new(StringComparer.Ordinal);

    public EpisodeIndex(IEnumerable<Episode> episodes)
    {
        foreach (var episode in episodes)
        {
            byId.TryAdd(episode.Id, episode);
        }
    }

    public static EpisodeIndex Empty { get; } = new([]);

    public Episode? Find(string id) => byId.GetValueOrDefault(id);

    public bool IsPlayable(string id) => Find(id)?.AudioUrl is not null;

    /// <summary>The episodes these ids name, in the ids' order; one no longer known is passed over.</summary>
    public IReadOnlyList<Episode> InOrder(IEnumerable<string> ids) => [.. ids.Select(Find).OfType<Episode>()];
}

/// <summary>What the player should hold after the episode it is playing.</summary>
public static class QueueTail
{
    /// <summary>
    /// What follows <paramref name="playing"/> in the queue; all of the queue when the one playing isn't in it, since nothing
    /// there can come before an episode that was taken out.
    /// </summary>
    public static IReadOnlyList<string> After(IReadOnlyList<string> queue, string? playing) =>
        playing is not null && queue.Contains(playing)
            ? [.. queue.SkipWhile(id => id != playing).Skip(1)]
            : [.. queue];

    /// <summary>Whether what the player holds isn't what it should. Replacing it is work, and most redraws change nothing.</summary>
    public static bool Differs(IReadOnlyList<string> held, IReadOnlyList<string> wanted) => !held.SequenceEqual(wanted, StringComparer.Ordinal);
}
