namespace Watch.Domain.Wave;

/// <summary>What one look at a part of the library came to.</summary>
public enum RefreshOutcome
{
    /// <summary>Score's edition is the one held: nothing more was asked.</summary>
    Unchanged,

    /// <summary>A new edition, gathered whole and held in place of the old.</summary>
    Gathered,

    /// <summary>Something stood in the way; what was held stays.</summary>
    Trouble,
}

/// <summary>One part looked at, how it went, and what stood in the way, if anything.</summary>
public sealed record LibraryRefreshed(LibraryPart Part, RefreshOutcome Outcome, WaveTrouble? Trouble);

/// <summary>
/// Gathering the library again when Score's changes (P14 C4, W-6.1.6). Score names each part's state by its edition
/// (<see cref="WaveIds.Edition"/>), a digest of everything in it, on every page. Every <see cref="Every"/> while Wave is open
/// the wrist asks each part's first page and compares its edition with the one held; only a new edition is gathered whole,
/// and what the wrist held stays until the new part is whole, so browse never empties while it gathers. Score tells the wrist
/// nothing unasked, so a change made on the phone reaches the wrist at the next look.
/// </summary>
public static class LibraryRefresh
{
    /// <summary>How often the wrist looks: chosen, not measured.</summary>
    public static readonly TimeSpan Every = TimeSpan.FromMinutes(10);

    /// <summary>The parts looked at, Now playing's words first.</summary>
    public static readonly IReadOnlyList<LibraryPart> Parts = [LibraryPart.Tracks, LibraryPart.Episodes, LibraryPart.Playlists];

    /// <summary>Whether it is time to look: never looked, <see cref="Every"/> gone by, or the clock gone back.</summary>
    public static bool Due(DateTimeOffset? checkedAt, DateTimeOffset now) => checkedAt is not { } at || now < at || now - at >= Every;

    /// <summary>Looks at one part, and gathers it whole when its edition is new (or nothing was held).</summary>
    public static async Task<LibraryRefreshed> RefreshAsync(HeldLibrary held, LibraryPart part, Func<LibraryAsk, Task<LibraryAnswer>> ask)
    {
        if (held.Edition(part) is { } edition)
        {
            var first = await ask(new LibraryAsk(part, 0));
            if (first.Page is null)
            {
                return new LibraryRefreshed(part, RefreshOutcome.Trouble, first.Trouble ?? WaveTrouble.Unreadable);
            }
            if (EditionOf(part, first.Page) is not { } heard)
            {
                return new LibraryRefreshed(part, RefreshOutcome.Trouble, WaveTrouble.Unreadable);
            }
            if (heard == edition)
            {
                return new LibraryRefreshed(part, RefreshOutcome.Unchanged, null);
            }
        }

        var fetch = await LibraryGathering.GatherPartAsync(part, ask);
        if (fetch.Gathered is not { } gathered)
        {
            return new LibraryRefreshed(part, RefreshOutcome.Trouble, fetch.Trouble ?? WaveTrouble.Unreadable);
        }
        held.Hold(gathered);
        return new LibraryRefreshed(part, RefreshOutcome.Gathered, null);
    }

    // The edition a page of the part was cut from; another part's page is no answer.
    private static string? EditionOf(LibraryPart part, WaveMessage page) => (part, page) switch
    {
        (LibraryPart.Tracks, LibraryTracks tracks) => tracks.Edition,
        (LibraryPart.Playlists, LibraryPlaylists lists) => lists.Edition,
        (LibraryPart.Episodes, LibraryEpisodes episodes) => episodes.Edition,
        _ => null,
    };
}
