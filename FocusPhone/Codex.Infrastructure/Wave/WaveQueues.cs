using Codex.Domain.Audio;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// The edit Score last held for one of its queues (P14 C2): the run it is (<see cref="Revision"/>), who made it and when,
/// and the order it was, in Score's own media ids. Kept beside the queue in Score's queue store, so a restart neither
/// loses the run nor takes the stored order for a new edit.
/// </summary>
public sealed record QueueEdit(long Revision, WaveSide By, DateTimeOffset At, IReadOnlyList<string> Order);

/// <summary>Score's queue as the wire carries it, the edit to hold, and whether that edit is new (to be kept).</summary>
public sealed record QueueNow(WaveQueue Queue, QueueEdit Held, bool Minted);

/// <summary>A place the watch reached in an item, later than the one Score's progress book holds for it.</summary>
public sealed record ResumePoint(string MediaId, TimeSpan Position, DateTimeOffset At);

/// <summary>
/// What a queue heard from the wrist comes to: the queue to answer with (the one both then hold), the edit to keep, the
/// order Score's queue store is to take (null when it is unchanged), and the places to write into the progress book.
/// </summary>
public sealed record QueueHeard(WaveQueue Answer, QueueEdit Held, IReadOnlyList<string>? Order, IReadOnlyList<ResumePoint> Resumes);

/// <summary>
/// Score's half of the one queue (A18, P14 C2, W-6.1.4): Score's two queues (<c>QueueStore</c>, one a medium) as
/// <see cref="WaveQueue"/>s, each item's resume point read from Score's progress book, and the edit each is. An order
/// that is no longer the one Score last held is a phone edit, one revision past it, made now; an edit heard from the wrist
/// is merged by <see cref="QueueMerge"/>, the rule both ends keep, and written back. An item Score cannot name is
/// dropped, and a queue it had to drop from is a new phone edit, so the two ends still agree.
/// </summary>
public static class WaveQueues
{
    public static QueueNow Current(
        WaveMedium medium, IReadOnlyList<string> order, QueueEdit? held, IReadOnlyCollection<PlaybackProgress> progress, WaveLibrary library,
        DateTimeOffset now, DateTimeOffset? changedAt = null)
    {
        var items = Entries(medium, order, progress, library);
        if (held is not null && held.Order.SequenceEqual(order, StringComparer.Ordinal))
        {
            return new QueueNow(new WaveQueue(medium, items, held.Revision, held.By, held.At), held, Minted: false);
        }
        if (held is null && order.Count == 0)
        {
            var empty = QueueMerge.Empty(medium);
            return new QueueNow(empty, new QueueEdit(empty.Revision, empty.By, empty.At, []), Minted: false);
        }

        // An order Score no longer holds as its last edit is the owner's own, on the phone: dated when the store saw it change
        // (finding 3), so a wrist edit made after it still wins, and never later than now; noticed now when no change was kept.
        var at = changedAt is { } changed && changed < now ? changed : now;
        var edit = new QueueEdit((held?.Revision ?? 0) + 1, WaveSide.Phone, at, [.. order]);
        return new QueueNow(new WaveQueue(medium, items, edit.Revision, edit.By, edit.At), edit, Minted: true);
    }

    /// <summary>
    /// When Score's stored order last changed, for its store to keep (the release C fix round, finding 3): a save of the order
    /// already stored keeps the moment it had; any other is now.
    /// </summary>
    public static DateTimeOffset ChangedAt(IReadOnlyList<string> stored, IReadOnlyList<string> saved, DateTimeOffset? was, DateTimeOffset now) =>
        was is { } kept && stored.SequenceEqual(saved, StringComparer.Ordinal) ? kept : now;

    /// <exception cref="ArgumentException">The queue heard is not of <paramref name="current"/>'s medium.</exception>
    public static QueueHeard Heard(
        WaveQueue heard, QueueNow current, WaveLibrary library, IReadOnlyCollection<PlaybackProgress> progress, DateTimeOffset now)
    {
        var merged = QueueMerge.Merge(current.Queue, heard);

        // What Score cannot name it cannot play or keep: it leaves the queue, and the queue left is a phone edit of its own.
        var named = merged.Items.Where(item => library.MediaId(merged.Medium, item.Id) is not null).ToList();
        var answer = named.Count == merged.Items.Count
            ? merged
            : new WaveQueue(merged.Medium, named, merged.Revision + 1, WaveSide.Phone, now);

        var shown = answer.Items.Select(item => library.MediaId(answer.Medium, item.Id)!).ToList();
        var stored = current.Held.Order;
        // The wrist was shown a window of the stored order: its order takes that window's places, and what it never saw (past
        // the cap, or what the library doesn't name) stays where it was (finding 5).
        var order = Splice(stored, Shown(answer.Medium, stored, library), shown);
        var book = progress.GroupBy(entry => entry.MediaId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var resumes = answer.Items
            .Select((item, index) => (Item: item, MediaId: shown[index]))
            .Where(pair => pair.Item.ResumeAt > DateTimeOffset.UnixEpoch
                && (!book.TryGetValue(pair.MediaId, out var held) || pair.Item.ResumeAt > held.UpdatedUtc))
            .Select(pair => new ResumePoint(pair.MediaId, pair.Item.Resume, pair.Item.ResumeAt))
            .ToList();

        // Only a wrist edit that won rewrites Score's store: when Score's own edit stands, its stored order (with anything in
        // it the wrist's library does not offer) is left exactly as it is.
        var wristWon = QueueMerge.IsLater(heard, current.Queue);
        return new QueueHeard(
            answer,
            wristWon ? new QueueEdit(answer.Revision, answer.By, answer.At, order) : current.Held,
            wristWon && !order.SequenceEqual(stored, StringComparer.Ordinal) ? order : null,
            resumes);
    }

    // The stored order as the wire carries it: items the library offers in this medium, each once, each with the book's
    // resume point and when it was taken, or nothing at the epoch for one never played.
    private static List<QueueEntry> Entries(WaveMedium medium, IReadOnlyList<string> order, IReadOnlyCollection<PlaybackProgress> progress, WaveLibrary library)
    {
        var book = progress.GroupBy(entry => entry.MediaId, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var items = new List<QueueEntry>();
        foreach (var index in Shown(medium, order, library))
        {
            var mediaId = order[index];
            var item = library.Item(mediaId)!.Value;
            items.Add(book.TryGetValue(mediaId, out var held)
                ? new QueueEntry(item.Id, Clamp(held.Position), held.UpdatedUtc < DateTimeOffset.UnixEpoch ? DateTimeOffset.UnixEpoch : held.UpdatedUtc)
                : new QueueEntry(item.Id, TimeSpan.Zero, DateTimeOffset.UnixEpoch));
        }
        return items;
    }

    // Where in the stored order the wire's window comes from: the items the library offers in this medium, each once, the
    // first WaveLimits.QueueItems of them.
    private static List<int> Shown(WaveMedium medium, IReadOnlyList<string> order, WaveLibrary library)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var places = new List<int>();
        for (var index = 0; index < order.Count && places.Count < WaveLimits.QueueItems; index++)
        {
            if (library.Item(order[index]) is { } item && item.Medium == medium && seen.Add(item.Id))
            {
                places.Add(index);
            }
        }
        return places;
    }

    // The wrist's order over the window's places, in order; one longer than the window goes on after its last place, one
    // shorter leaves its last places empty. Everything else stored keeps its place, unless the wrist's order now holds it. A
    // wrist order at the cap was cut by it: what it pushed off the window's end goes on just after, not out of the queue.
    private static List<string> Splice(IReadOnlyList<string> stored, IReadOnlyList<int> places, IReadOnlyList<string> wrist)
    {
        var placed = new HashSet<string>(wrist, StringComparer.Ordinal);
        var window = new HashSet<int>(places);
        var full = wrist.Count >= WaveLimits.QueueItems;
        var pushed = full ? places.Select(index => stored[index]).Where(id => !placed.Contains(id)).ToList() : [];
        var last = places.Count == 0 ? -1 : places[^1];
        var next = 0;
        var spliced = new List<string>(stored.Count + wrist.Count);
        if (last < 0)
        {
            spliced.AddRange(wrist);
            next = wrist.Count;
        }
        for (var index = 0; index < stored.Count; index++)
        {
            if (window.Contains(index))
            {
                if (next < wrist.Count)
                {
                    spliced.Add(wrist[next++]);
                }
                if (index == last)
                {
                    spliced.AddRange(wrist.Skip(next));
                    next = wrist.Count;
                    spliced.AddRange(pushed);
                }
            }
            else if (!placed.Contains(stored[index]))
            {
                spliced.Add(stored[index]);
            }
        }
        return spliced;
    }

    private static TimeSpan Clamp(TimeSpan position) =>
        position < TimeSpan.Zero ? TimeSpan.Zero
        : position > WaveLimits.Length ? WaveLimits.Length
        : TimeSpan.FromMilliseconds(Math.Floor(position.TotalMilliseconds));
}
