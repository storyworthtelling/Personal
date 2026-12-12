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

/// <summary>What follows, the item it is about, and how many items were stepped over to reach it (the phone away).</summary>
public sealed record AfterEnd(AfterKind Kind, string? Next, int Skipped = 0);

/// <summary>
/// The watch's own player (W-6.1.1, W-6.1.2): it holds the item playing and, when the watch already knows where to fetch it,
/// the one after it, so the next item's start is fetched before the first ends (A17), and nothing further. Where each item is
/// fetched from is asked of the phone ahead of time while the phone is in reach, at most <see cref="Ahead"/> items on (A83).
/// </summary>
public static class WristPlan
{
    /// <summary>
    /// How many items ahead the wrist asks where to fetch from: about two and a half hours of songs, so a run with the phone left
    /// at home doesn't run out of places to fetch from (Phase 2, release 1; it was ten).
    /// </summary>
    public const int Ahead = 40;

    /// <summary>The items the player holds: the item, then the next when <paramref name="held"/> says the watch can fetch it.</summary>
    public static IReadOnlyList<string> Window(WaveQueue queue, string item, Func<string, bool> held) =>
        Queued(queue, item) && QueueMerge.Next(queue, item) is { } next && held(next) ? [item, next] : [item];

    /// <summary>
    /// What follows <paramref name="item"/> at its end. With the phone away and <paramref name="held"/> given (the watch knows
    /// where to fetch an item from), a run goes on (Phase 2, release 1): an item that plays only through the phone, or one the
    /// watch can't fetch, is stepped over to the next the watch can play, and only when none is left does it need the phone.
    /// </summary>
    public static AfterEnd AtEnd(WaveQueue queue, string item, HeldLibrary library, bool phoneNear, Func<string, bool>? held = null)
    {
        if (!Queued(queue, item) || QueueMerge.Next(queue, item) is not { } next)
        {
            return new AfterEnd(AfterKind.End, null);
        }
        if (library.Item(next)?.Phone != true && (phoneNear || held is null || held(next)))
        {
            return new AfterEnd(AfterKind.PlayHere, next);
        }
        if (phoneNear)
        {
            return new AfterEnd(AfterKind.PlayOnPhone, next);
        }
        if (held is null)
        {
            return new AfterEnd(AfterKind.NeedsPhone, next);
        }

        var skipped = 1;
        for (var on = QueueMerge.Next(queue, next); on is not null; on = QueueMerge.Next(queue, on), skipped++)
        {
            if (library.Item(on)?.Phone != true && held(on))
            {
                return new AfterEnd(AfterKind.PlayHere, on, skipped);
            }
        }
        return new AfterEnd(AfterKind.NeedsPhone, next);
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
