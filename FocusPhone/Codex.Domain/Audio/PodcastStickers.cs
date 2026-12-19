using Codex.Domain.Music;
using Storyworthtelling.Time;

namespace Codex.Domain.Audio;

/// <summary>
/// The Podcasts tab's shelf as the approved board lays it (Dec 2026): each show's logo a sticker on score paper, two
/// to a row and turned more than a clipping is, since a sticker is pressed on by hand, with its name and how many are
/// new under it.
/// </summary>
public static class PodcastStickers
{
    /// <summary>The board's page width, which every place scales from.</summary>
    public const float BoardWidthDp = 310;
    private const float Sticker = 104;
    private const float RowPitch = 166;

    /// <summary>The room under a sticker for its name and its count.</summary>
    public const float WordsDp = 44;

    /// <summary>The board's four turns, taken in turn.</summary>
    private static readonly float[] Tilts = [-6, 5, 4, -4];

    public static ClippingPlace Place(int index, float widthDp)
    {
        var scale = widthDp / BoardWidthDp;
        var row = index / 2;
        var column = index % 2;
        var odd = row % 2;
        var left = (column == 0 ? 26 : 176) + (8 * odd);
        var top = (row * RowPitch) + (column == 1 ? 0 : odd == 1 ? 4 : 8);
        return new(left * scale, top * scale, Sticker * scale, Sticker * scale, Tilts[index % Tilts.Length]);
    }

    /// <summary>The shelf's height for this many shows, each sticker's words included.</summary>
    public static float HeightDp(int shows, float widthDp) => (shows + 1) / 2 * RowPitch * widthDp / BoardWidthDp;
}

/// <summary>One of the newest episodes under the stickers: the episode, its show's name and its length, if the feed gave one.</summary>
public sealed record NewEpisode(Episode Episode, string Show, string? Length);

/// <summary>The Podcasts tab's words (the approved board).</summary>
public static class PodcastWords
{
    /// <summary>"4 shows · 7 new episodes", the line under the header; none with nothing new.</summary>
    public static string? Line(IReadOnlyList<ShowSummary> shelf) => shelf.Count == 0 ? null
        : $"{Quantities.Count(shelf.Count, "show")} · {Quantities.Count(shelf.Sum(show => show.UnplayedCount), "new episode")}";

    /// <summary>"2 new", under a sticker.</summary>
    public static string New(ShowSummary show) => $"{Quantities.Number(show.UnplayedCount)} new";

    /// <summary>The newest unplayed episodes across every show, newest first.</summary>
    public static IReadOnlyList<NewEpisode> Newest(
        IEnumerable<Episode> episodes,
        IReadOnlyDictionary<string, string> feedTitles,
        IReadOnlySet<string> doneIds,
        int take) =>
        [.. episodes
            .Where(episode => !doneIds.Contains(episode.Id))
            .OrderByDescending(episode => episode.PublishedUtc)
            .Take(take)
            .Select(episode => new NewEpisode(
                episode,
                feedTitles.TryGetValue(episode.FeedId, out var title) ? title : episode.FeedId,
                episode.Duration is { } length ? Quantities.Duration(length) : null))];
}
