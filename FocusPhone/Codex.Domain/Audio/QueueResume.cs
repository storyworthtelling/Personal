namespace Codex.Domain.Audio;

/// <summary>
/// Where a stored queue picks up again (Playing's switch between the last music queue and the last podcast queue,
/// owner's request, Dec 2026): the queue's item played most recently, or the one after it when that one finished; a
/// queue never played starts at the top. The position within it is the progress book's, so it is never kept twice.
/// </summary>
public static class QueueResume
{
    public sealed record Point(int Index, string Id);

    public static Point? Pick(IReadOnlyList<string> queue, IEnumerable<PlaybackProgress> progress)
    {
        if (queue.Count == 0)
        {
            return null;
        }

        var inQueue = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < queue.Count; i++)
        {
            inQueue.TryAdd(queue[i], i);
        }

        var last = progress
            .Where(entry => inQueue.ContainsKey(entry.MediaId))
            .OrderByDescending(entry => entry.UpdatedUtc)
            .FirstOrDefault();
        if (last is null)
        {
            return new Point(0, queue[0]);
        }

        var index = inQueue[last.MediaId];
        if (last.IsComplete && index + 1 < queue.Count)
        {
            index++;
        }

        return new Point(index, queue[index]);
    }
}
