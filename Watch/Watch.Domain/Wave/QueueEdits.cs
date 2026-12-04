namespace Watch.Domain.Wave;

/// <summary>Why an edit from the wrist was not made.</summary>
public enum QueueRefusal
{
    None,

    /// <summary>The queue holds <see cref="WaveLimits.QueueItems"/> already, and the item is new to it.</summary>
    Full,

    /// <summary>A song asked into the podcasts' queue, or an episode into the music's.</summary>
    WrongKind,
}

/// <summary>An edit's queue (the one held, unchanged, when refused) and why it was refused, if it was.</summary>
public sealed record QueueChange(WaveQueue Queue, QueueRefusal Refusal);

/// <summary>A removal: the queue without the item, the item as it was (its resume point too) and where it stood.</summary>
public sealed record QueueRemoval(WaveQueue Queue, QueueEntry Entry, int Index);

/// <summary>
/// Editing the one queue from the wrist (P14 C4, W-6.1.4, A18): each edit is <see cref="QueueMerge.Edit"/> of the queue held,
/// one revision past it, so it travels on <c>wave/queue</c> as any edit does and the phone's merge keeps it; an item kept keeps
/// its resume point. An item already queued is moved, never queued twice.
/// </summary>
public static class QueueEdits
{
    /// <summary>The item straight after <paramref name="playing"/> (first, with nothing playing or it no longer queued).</summary>
    public static QueueChange PlayNext(WaveQueue held, string id, string? playing, WaveSide by, DateTimeOffset at)
    {
        if (Refused(held, id) is { } refusal)
        {
            return new QueueChange(held, refusal);
        }
        var order = Without(held, id);
        var after = playing is null || playing == id ? -1 : order.IndexOf(playing);
        order.Insert(after + 1, id);
        return Made(held, order, by, at);
    }

    /// <summary>The item last.</summary>
    public static QueueChange AddToEnd(WaveQueue held, string id, WaveSide by, DateTimeOffset at)
    {
        if (Refused(held, id) is { } refusal)
        {
            return new QueueChange(held, refusal);
        }
        var order = Without(held, id);
        order.Add(id);
        return Made(held, order, by, at);
    }

    /// <summary>The item first, the rest after it in their order (an episode tapped in browse).</summary>
    public static QueueChange PlayNow(WaveQueue held, string id, WaveSide by, DateTimeOffset at) => PlayNext(held, id, null, by, at);

    /// <summary>
    /// The queue becomes the list a song was tapped in (an album, a playlist, an artist's songs), in its order; a list longer
    /// than the queue may hold starts at the tapped song.
    /// </summary>
    public static QueueChange PlayList(WaveQueue held, IReadOnlyList<string> items, string id, WaveSide by, DateTimeOffset at)
    {
        if (!WaveIds.IsItem(held.Medium, id))
        {
            return new QueueChange(held, QueueRefusal.WrongKind);
        }
        var order = items.Where(item => WaveIds.IsItem(held.Medium, item)).Distinct(StringComparer.Ordinal).ToList();
        if (!order.Contains(id, StringComparer.Ordinal))
        {
            order = [id];
        }
        if (order.Count > WaveLimits.QueueItems)
        {
            order = order.Skip(order.IndexOf(id)).ToList();
        }
        return Made(held, order, by, at);
    }

    /// <summary>The queue without the item, or null when it isn't queued.</summary>
    public static QueueRemoval? Remove(WaveQueue held, string id, WaveSide by, DateTimeOffset at)
    {
        var index = held.Items.ToList().FindIndex(item => item.Id == id);
        if (index < 0)
        {
            return null;
        }
        var order = Without(held, id);
        return new QueueRemoval(QueueMerge.Edit(held, order, by, at), held.Items[index], index);
    }

    /// <summary>
    /// The removed item put back where it stood (last, if the queue has since grown shorter), with its resume point. One already
    /// back changes nothing.
    /// </summary>
    public static WaveQueue Restore(WaveQueue held, QueueRemoval removal, WaveSide by, DateTimeOffset at)
    {
        if (held.Items.Any(item => item.Id == removal.Entry.Id))
        {
            return held;
        }
        var order = held.Items.Select(item => item.Id).ToList();
        order.Insert(Math.Min(removal.Index, order.Count), removal.Entry.Id);
        var edit = QueueMerge.Edit(held, order, by, at);
        var items = edit.Items.Select(item => item.Id == removal.Entry.Id ? removal.Entry : item).ToList();
        return edit with { Items = items };
    }

    private static QueueRefusal? Refused(WaveQueue held, string id)
    {
        if (!WaveIds.IsItem(held.Medium, id))
        {
            return QueueRefusal.WrongKind;
        }
        if (held.Items.Count >= WaveLimits.QueueItems && held.Items.All(item => item.Id != id))
        {
            return QueueRefusal.Full;
        }
        return null;
    }

    private static List<string> Without(WaveQueue held, string id) => held.Items.Select(item => item.Id).Where(item => item != id).ToList();

    private static QueueChange Made(WaveQueue held, List<string> order, WaveSide by, DateTimeOffset at) =>
        new(QueueMerge.Edit(held, order, by, at), QueueRefusal.None);
}
