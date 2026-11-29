namespace Watch.Domain.Wave;

/// <summary>
/// What Now playing needs of one library item (A17, A19): its id, which queue it belongs to, its words, its length (zero when
/// not known) and whether it plays only through the phone (A62). An episode's artist is its show. Never where it lives (A73).
/// </summary>
public sealed record WaveItem(string Id, WaveMedium Medium, string Title, string Artist, TimeSpan Length, bool Phone)
{
    /// <summary>A track: its title, its artist (or, with none, its album's), its length and its flag.</summary>
    public static WaveItem Of(WaveTrack track) =>
        new(track.Id, WaveMedium.Music, Titled(track.Title), string.IsNullOrWhiteSpace(track.Artist) ? track.AlbumArtist : track.Artist, track.Length, track.Phone);

    /// <summary>An episode: its title, and its show for its artist.</summary>
    public static WaveItem Of(WaveEpisode episode) => new(episode.Id, WaveMedium.Podcast, Titled(episode.Title), episode.ShowTitle, episode.Length, false);

    private static string Titled(string title) => string.IsNullOrWhiteSpace(title) ? WaveWords.Untitled : title;
}

/// <summary>
/// The library the wrist last gathered, a part at a time (tracks, episodes), held in memory for Wave's process only and never
/// written down: the phone keeps the record. Shared between the screen and the pool it gathers on, so every access is locked.
/// </summary>
public sealed class HeldLibrary
{
    private readonly object gate = new();
    private readonly Dictionary<LibraryPart, IReadOnlyDictionary<string, WaveItem>> parts = [];
    private readonly Dictionary<LibraryPart, string> editions = [];

    /// <summary>The item by its id, or null when it is not gathered (yet).</summary>
    public WaveItem? Item(string? id)
    {
        if (id is null)
        {
            return null;
        }
        lock (gate)
        {
            foreach (var part in parts.Values)
            {
                if (part.TryGetValue(id, out var item))
                {
                    return item;
                }
            }
            return null;
        }
    }

    /// <summary>Holds one part whole, gathered from <paramref name="edition"/>, in place of whatever that part held.</summary>
    public void Hold(LibraryPart part, string edition, IEnumerable<WaveItem> items)
    {
        var held = new Dictionary<string, WaveItem>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            held.TryAdd(item.Id, item);
        }
        lock (gate)
        {
            parts[part] = held;
            editions[part] = edition;
        }
    }

    /// <summary>The edition a part was gathered from, or null when it has not been.</summary>
    public string? Edition(LibraryPart part)
    {
        lock (gate)
        {
            return editions.GetValueOrDefault(part);
        }
    }

    /// <summary>How many items are held.</summary>
    public int Count
    {
        get
        {
            lock (gate)
            {
                return parts.Values.Sum(part => part.Count);
            }
        }
    }

    public override string ToString() => $"HeldLibrary {{ {Count} items }}";
}

/// <summary>One page asked of the phone, or what stood in the way of it.</summary>
public sealed record LibraryAnswer(WaveMessage? Page, WaveTrouble? Trouble);

/// <summary>A part of the library gathered whole, with its edition, or what stood in the way of it.</summary>
public sealed record LibraryFetch(IReadOnlyList<WaveItem>? Items, string? Edition, WaveTrouble? Trouble);

/// <summary>
/// Gathering one part of the phone's library a page at a time (P14 C3), as Dash gathers the Rolodex: from the first page, each
/// in turn until the last, every page of the first page's edition and count, or the library changed between them and the wrist
/// starts again; after <see cref="Restarts"/> it says the library kept changing. Tracks and episodes are what Now playing names;
/// playlists are browse's (W-6.1.6).
/// </summary>
public static class LibraryGathering
{
    /// <summary>How many times the wrist starts again when the library changes under it.</summary>
    public const int Restarts = 2;

    /// <exception cref="ArgumentException">Playlists are asked for by browse, not gathered here.</exception>
    public static async Task<LibraryFetch> GatherAsync(LibraryPart part, Func<LibraryAsk, Task<LibraryAnswer>> ask)
    {
        if (part == LibraryPart.Playlists)
        {
            throw new ArgumentException("Now playing gathers tracks and episodes; playlists are browse's.", nameof(part));
        }

        var items = new List<WaveItem>();
        string? edition = null;
        var pages = 0;
        var next = 0;
        var restarts = 0;
        while (true)
        {
            var answer = await ask(new LibraryAsk(part, next));
            if (answer.Page is null)
            {
                return new LibraryFetch(null, null, answer.Trouble ?? WaveTrouble.Unreadable);
            }
            if (Read(part, answer.Page) is not { } page)
            {
                return new LibraryFetch(null, null, WaveTrouble.Unreadable);
            }

            if (page.Page != next || (next > 0 && (page.Edition != edition || page.Pages != pages)))
            {
                if (++restarts > Restarts)
                {
                    return new LibraryFetch(null, null, WaveTrouble.Changing);
                }
                items.Clear();
                next = 0;
                continue;
            }

            if (next == 0)
            {
                edition = page.Edition;
                pages = page.Pages;
            }
            items.AddRange(page.Items);
            if (next + 1 >= pages)
            {
                return new LibraryFetch(items, edition, null);
            }
            next++;
        }
    }

    // A page of the part asked for, as items; any other page is no answer to it.
    private static (int Page, int Pages, string Edition, IEnumerable<WaveItem> Items)? Read(LibraryPart part, WaveMessage page) => (part, page) switch
    {
        (LibraryPart.Tracks, LibraryTracks tracks) => (tracks.Page, tracks.Pages, tracks.Edition, tracks.Tracks.Select(WaveItem.Of)),
        (LibraryPart.Episodes, LibraryEpisodes episodes) => (episodes.Page, episodes.Pages, episodes.Edition, episodes.Episodes.Select(WaveItem.Of)),
        _ => null,
    };
}
