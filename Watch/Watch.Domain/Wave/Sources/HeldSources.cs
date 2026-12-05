namespace Watch.Domain.Wave.Sources;

/// <summary>
/// What the watch holds of the sources Score handed it (P14 C2, the owner's to overturn): in memory only, for the life of
/// Wave's process (the session), so the next track can be fetched while the phone is away; never written down, never
/// logged, and let go when the process ends. At most <see cref="Most"/> are held, one queue's worth; past that the one
/// least recently asked for goes. A refusal is not held, and lets go of what was: whether a track plays through the phone is the library's flag.
/// </summary>
public sealed class HeldSources
{
    /// <summary>How many sources are held at most.</summary>
    public const int Most = WaveLimits.QueueItems;

    private readonly object gate = new();

    // Most recently asked for or held last, so the first is the one to let go.
    private readonly LinkedList<SourceMessage> order = new();
    private readonly Dictionary<string, LinkedListNode<SourceMessage>> byId = new(StringComparer.Ordinal);

    /// <summary>
    /// Holds what Score answered: a track's or an episode's whereabouts, in place of any held for it. A refusal lets go of
    /// whatever was held for the item, since the phone no longer names it; anything else is not held.
    /// </summary>
    public void Hold(SourceMessage answer)
    {
        lock (gate)
        {
            switch (answer)
            {
                case TrackSource { Id: var track }:
                    Put(track, answer);
                    break;
                case EpisodeSource { Id: var episode }:
                    Put(episode, answer);
                    break;
                case NoSource { Id: var refused }:
                    Remove(refused);
                    break;
            }
        }
    }

    /// <summary>The whereabouts held for <paramref name="id"/>, or null; asking keeps it from being let go next.</summary>
    public SourceMessage? For(string id)
    {
        lock (gate)
        {
            if (!byId.TryGetValue(id, out var node))
            {
                return null;
            }
            order.Remove(node);
            order.AddLast(node);
            return node.Value;
        }
    }

    /// <summary>Lets one go: Drive refused it, or the library no longer has it.</summary>
    public void Forget(string id)
    {
        lock (gate)
        {
            Remove(id);
        }
    }

    /// <summary>How many are held.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return byId.Count;
            }
        }
    }

    public override string ToString() => "HeldSources { [whereabouts held in memory] }";

    private void Put(string id, SourceMessage answer)
    {
        Remove(id);
        byId[id] = order.AddLast(answer);
        while (byId.Count > Most && order.First is { } oldest)
        {
            Remove(Key(oldest.Value));
        }
    }

    private void Remove(string id)
    {
        if (byId.Remove(id, out var node))
        {
            order.Remove(node);
        }
    }

    private static string Key(SourceMessage held) => held switch
    {
        TrackSource track => track.Id,
        EpisodeSource episode => episode.Id,
        _ => string.Empty,
    };
}
