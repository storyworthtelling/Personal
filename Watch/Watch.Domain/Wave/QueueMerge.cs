namespace Watch.Domain.Wave;

/// <summary>
/// One queue shared by both devices (A18, P14 W-6.1.4): each holds a copy, either may edit it, and when they hear each
/// other they hold the same one. The order is the later edit's whole (a last-writer-wins register: revision, then the
/// later moment, then the phone, the library's home), and each item's resume point is the later of the two taken for it,
/// so a device playing an episode never loses its place to the other's reorder, and a reorder is never undone by a tick of
/// the player. Merging is the same whichever side merges, in any order and any number of times. Edits made apart, at the
/// same revision, keep the later one's order whole: the earlier one's is not woven in (overturnable).
/// </summary>
public static class QueueMerge
{
    /// <summary>The queue nobody has edited: no items, revision 0.</summary>
    public static WaveQueue Empty(WaveMedium medium) => new(medium, [], 0, WaveSide.Phone, DateTimeOffset.UnixEpoch);

    /// <summary>
    /// <paramref name="by"/>'s edit of the queue it holds: the order given (an id of the queue's own kind, once, where it
    /// first appears, and at most <see cref="WaveLimits.QueueItems"/>), one revision past the held one, at
    /// <paramref name="at"/>. An item kept keeps its resume point; a new one starts from nothing.
    /// </summary>
    public static WaveQueue Edit(WaveQueue held, IReadOnlyList<string> order, WaveSide by, DateTimeOffset at)
    {
        var kept = held.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var items = order
            .Where(id => WaveIds.IsItem(held.Medium, id))
            .Distinct(StringComparer.Ordinal)
            .Take(WaveLimits.QueueItems)
            .Select(id => kept.TryGetValue(id, out var item) ? item : new QueueEntry(id, TimeSpan.Zero, DateTimeOffset.UnixEpoch))
            .ToList();
        return new WaveQueue(held.Medium, items, held.Revision + 1, by, at);
    }

    /// <summary>
    /// A resume point taken while <paramref name="item"/> plays, at <paramref name="at"/>: no new revision, so it never undoes
    /// the other side's edit. An older point than the one held, or an item not in the queue, changes nothing.
    /// </summary>
    public static WaveQueue Resumed(WaveQueue held, string item, TimeSpan position, DateTimeOffset at)
    {
        var point = new QueueEntry(item, Clamp(position), at);
        var changed = false;
        var items = held.Items.Select(entry =>
        {
            if (entry.Id != item || !Later(point, entry))
            {
                return entry;
            }
            changed = true;
            return point;
        }).ToList();
        return changed ? held with { Items = items } : held;
    }

    /// <summary>Whether <paramref name="a"/> is a later edit than <paramref name="b"/>: revision, then the later moment, then the phone.</summary>
    public static bool IsLater(WaveQueue a, WaveQueue b)
    {
        if (a.Revision != b.Revision)
        {
            return a.Revision > b.Revision;
        }
        if (a.At != b.At)
        {
            return a.At > b.At;
        }
        return a.By == WaveSide.Phone && b.By != WaveSide.Phone;
    }

    /// <summary>The one queue both hold after hearing each other: the later edit's order, each item at its later resume point.</summary>
    /// <exception cref="ArgumentException">The two are not the same medium's queue.</exception>
    public static WaveQueue Merge(WaveQueue held, WaveQueue heard)
    {
        if (held.Medium != heard.Medium)
        {
            throw new ArgumentException($"A {held.Medium} queue can't merge with a {heard.Medium} one.", nameof(heard));
        }

        var (winner, other) = IsLater(heard, held) ? (heard, held) : (held, heard);
        var theirs = other.Items.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var items = winner.Items
            .Select(item => theirs.TryGetValue(item.Id, out var point) && Later(point, item) ? point : item)
            .ToList();
        return winner with { Items = items };
    }

    /// <summary>What plays after <paramref name="item"/> (the first, for none or one no longer queued), or null at the end.</summary>
    public static string? Next(WaveQueue queue, string? item)
    {
        var at = item is null ? -1 : queue.Items.ToList().FindIndex(entry => entry.Id == item);
        var next = at + 1;
        return next < queue.Items.Count ? queue.Items[next].Id : null;
    }

    /// <summary>Whether two copies are the same queue: the same order, resume points and edit.</summary>
    public static bool Same(WaveQueue a, WaveQueue b) =>
        a.Medium == b.Medium && a.Revision == b.Revision && a.By == b.By && a.At == b.At && a.Items.SequenceEqual(b.Items);

    // The later of two resume points for one item: taken later, then further in, so the choice is the same either way round.
    private static bool Later(QueueEntry a, QueueEntry b) => a.ResumeAt != b.ResumeAt ? a.ResumeAt > b.ResumeAt : a.Resume > b.Resume;

    private static TimeSpan Clamp(TimeSpan position) =>
        position < TimeSpan.Zero ? TimeSpan.Zero : position > WaveLimits.Length ? WaveLimits.Length : position;
}
