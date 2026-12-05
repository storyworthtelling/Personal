namespace Watch.Domain.Wave;

/// <summary>
/// Browse's pages by the opaque name a screen is handed (P14 C4; fix round, finding 13), held in memory only and capped at
/// <see cref="Most"/>: a screen the system ends without finishing never forgets its own, so past the cap the oldest goes. A
/// screen whose page has gone opens on Browse's first page. Safe from any thread.
/// </summary>
public sealed class BrowsePages<TPage>
    where TPage : class
{
    /// <summary>The most pages held: deeper than anyone browses on a wrist.</summary>
    public const int Most = 32;

    private readonly Lock gate = new();
    private readonly LinkedList<string> order = new();
    private readonly Dictionary<string, (TPage Page, LinkedListNode<string> Node)> pages = new(StringComparer.Ordinal);

    public int Count
    {
        get
        {
            lock (gate)
            {
                return pages.Count;
            }
        }
    }

    public void Keep(string name, TPage page)
    {
        lock (gate)
        {
            Drop(name);
            pages[name] = (page, order.AddLast(name));
            while (pages.Count > Most && order.First is { } oldest)
            {
                Drop(oldest.Value);
            }
        }
    }

    public TPage? Find(string name)
    {
        lock (gate)
        {
            return pages.TryGetValue(name, out var held) ? held.Page : null;
        }
    }

    public void Forget(string name)
    {
        lock (gate)
        {
            Drop(name);
        }
    }

    private void Drop(string name)
    {
        if (pages.Remove(name, out var held))
        {
            order.Remove(held.Node);
        }
    }
}
