namespace Watch.Domain.Wave;

/// <summary>What follows an item the watch played to its end.</summary>
public enum AfterKind
{
    /// <summary>The next item, here.</summary>
    PlayHere,

    /// <summary>The next item plays only through the phone, which is near: the phone plays it (A62).</summary>
    PlayOnPhone,

    /// <summary>The next item plays only through the phone, which is away: the watch stops and says so.</summary>
    NeedsPhone,

    /// <summary>The queue is done.</summary>
    End,
}

/// <summary>What follows, and the item it is about.</summary>
public sealed record AfterEnd(AfterKind Kind, string? Next);

/// <summary>
/// The watch's own player (W-6.1.1, W-6.1.2): it holds the item playing and, when the watch already knows where to fetch it,
/// the one after it, so the next item's start is fetched before the first ends (A17), and nothing further. Where each item is
/// fetched from is asked of the phone ahead of time while the phone is in reach, at most <see cref="Ahead"/> items on (A83).
/// </summary>
public static class WristPlan
{
    /// <summary>How many items ahead the wrist asks where to fetch from.</summary>
    public const int Ahead = 10;

    /// <summary>The items the player holds: the item, then the next when <paramref name="held"/> says the watch can fetch it.</summary>
    public static IReadOnlyList<string> Window(WaveQueue queue, string item, Func<string, bool> held) =>
        Queued(queue, item) && QueueMerge.Next(queue, item) is { } next && held(next) ? [item, next] : [item];

    /// <summary>What follows <paramref name="item"/> at its end.</summary>
    public static AfterEnd AtEnd(WaveQueue queue, string item, HeldLibrary library, bool phoneNear)
    {
        if (!Queued(queue, item) || QueueMerge.Next(queue, item) is not { } next)
        {
            return new AfterEnd(AfterKind.End, null);
        }
        if (library.Item(next)?.Phone != true)
        {
            return new AfterEnd(AfterKind.PlayHere, next);
        }
        return new AfterEnd(phoneNear ? AfterKind.PlayOnPhone : AfterKind.NeedsPhone, next);
    }

    /// <summary>The items, from <paramref name="item"/> on, whose whereabouts to ask for: not held, and not ones that play only through the phone.</summary>
    public static IReadOnlyList<string> Wanted(WaveQueue queue, string? item, Func<string, bool> held, HeldLibrary library)
    {
        IEnumerable<string> from;
        if (item is null)
        {
            from = queue.Items.Select(entry => entry.Id);
        }
        else if (Queued(queue, item))
        {
            from = queue.Items.Select(entry => entry.Id).SkipWhile(id => id != item);
        }
        else
        {
            from = [item];
        }
        return from.Take(Ahead).Where(id => !held(id) && library.Item(id)?.Phone != true).ToList();
    }

    /// <summary>The queue an item belongs to, by its id.</summary>
    public static WaveMedium MediumOf(string id) => WaveIds.IsEpisode(id) ? WaveMedium.Podcast : WaveMedium.Music;

    private static bool Queued(WaveQueue queue, string item) => queue.Items.Any(entry => entry.Id == item);
}
