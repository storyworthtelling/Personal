using System.Text.RegularExpressions;
using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>One line of what a music app lists for other apps: a song to play, a list to open, or both.</summary>
public sealed record AppShelfItem(string Id, string Title, bool Opens, bool Plays);

/// <summary>
/// What another music app lists of its library when asked the way a car asks: a test of whether YouTube Music's app lets
/// Score in, and how much it lists (the owner's request, Jan 2027). Nothing it lists is kept.
/// </summary>
/// <param name="Top">The names at the top, for the page only.</param>
/// <param name="Silent">Lists it never answered for.</param>
/// <param name="Cut">Whether the look stopped at its own limit with lists still to open.</param>
public sealed partial record AppShelf(
    IReadOnlyList<string> Top, int Lists, int Songs, int WithVideoId, int Largest, int Silent, bool Cut)
{
    private const int MostLists = 150;
    private const int Deepest = 4;

    /// <param name="ask">Opens a list: its lines, or null when the app didn't answer.</param>
    public static async Task<AppShelf> WalkAsync(
        string root, Func<string, Task<IReadOnlyList<AppShelfItem>?>> ask, CancellationToken cancellationToken)
    {
        var waiting = new Queue<(string Id, int Depth)>([(root, 0)]);
        var known = new HashSet<string>(StringComparer.Ordinal) { root };
        var songs = new HashSet<string>(StringComparer.Ordinal);
        IReadOnlyList<string> top = [];
        var (lists, largest, silent) = (0, 0, 0);
        // The limit on time keeps what was found so far.
        while (lists + silent < MostLists && !cancellationToken.IsCancellationRequested && waiting.TryDequeue(out var next))
        {
            if (await ask(next.Id) is not { } items)
            {
                silent++;
                continue;
            }

            if (next.Depth == 0)
            {
                top = [.. items.Select(item => item.Title).Where(title => title.Length > 0)];
            }

            lists++;
            largest = Math.Max(largest, items.Count(item => item.Plays && !item.Opens));
            songs.UnionWith(items.Where(item => item.Plays && !item.Opens).Select(item => item.Id));
            foreach (var item in items.Where(item => item.Opens && next.Depth < Deepest && known.Add(item.Id)))
            {
                waiting.Enqueue((item.Id, next.Depth + 1));
            }
        }

        return new(top, lists, songs.Count, songs.Count(id => VideoId().IsMatch(id)), largest, silent, waiting.Count > 0);
    }

    /// <summary>What the page says.</summary>
    public string Words()
    {
        if (Songs == 0)
        {
            return Top.Count == 0 ? "YouTube Music let Score in, but listed nothing."
                : $"YouTube Music let Score in and listed {string.Join(", ", Top)}, but no songs.";
        }

        var words = $"YouTube Music let Score in. It listed {Quantities.Count(Songs, "song", "songs")} in {Quantities.Count(Lists, "list", "lists")}";
        words += Top.Count > 0 ? $", under {string.Join(", ", Top)}." : ".";
        return Cut ? words + " There was more than Score looked at." : words;
    }

    /// <summary>The log's line: counts only, never a name.</summary>
    public string Log() =>
        $"YOUTUBE LIBRARY TEST let in: {Top.Count} at the top, {Lists} lists, {Songs} songs, {WithVideoId} with a video id, " + // not copy: a log line
        $"largest list {Largest}, {Silent} unanswered{(Cut ? ", cut short" : "")}"; // not copy: a log line

    // An id on its own, or inside a longer one of the app's own.
    [GeneratedRegex(@"(?<![A-Za-z0-9_-])[A-Za-z0-9_-]{11}(?![A-Za-z0-9_-])")]
    private static partial Regex VideoId();
}
