using System.Text;
using System.Text.RegularExpressions;
using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>A song as the export's song list names it.</summary>
public sealed record ExportedSong(string VideoId, string Title, string Album, string Artist);

/// <summary>A playlist as the export has it: its name and which videos, in order. It doesn't name the songs.</summary>
public sealed record ExportedPlaylist(string Name, IReadOnlyList<string> VideoIds);

/// <summary>
/// A YouTube Music library as Google Takeout exports it: one list of the songs saved to the library, and a file a playlist.
/// Columns are found by their headings, since Google has changed their order and number before.
/// </summary>
public sealed partial record YouTubeMusicExport(IReadOnlyList<ExportedSong> Songs, IReadOnlyList<ExportedPlaylist> Playlists)
{
    // Takeout's own file names.
    private const string SongList = "music library songs.csv"; // not copy: a file name
    private const string PlaylistList = "playlists.csv"; // not copy: a file name
    private const string PlaylistEnding = "-videos.csv"; // not copy: a file name
    private const string WatchLater = "Watch later"; // not copy: YouTube's own list, of videos rather than music

    public bool IsEmpty => Songs.Count == 0 && Playlists.Count == 0;

    /// <summary>Whether a file of the export is one to read, by its path in the archive.</summary>
    public static bool Wants(string path) => FileName(path) is var name
        && (Same(name, SongList) || Same(name, PlaylistList) || name.EndsWith(PlaylistEnding, StringComparison.OrdinalIgnoreCase));

    public static YouTubeMusicExport Read(IEnumerable<(string Path, string Text)> files)
    {
        var songs = new List<ExportedSong>();
        var playlists = new List<(string Name, IReadOnlyList<string> Ids)>();
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, text) in files.OrderBy(file => file.Path, StringComparer.OrdinalIgnoreCase))
        {
            var name = FileName(path);
            if (Same(name, SongList))
            {
                songs.AddRange(ReadSongs(text));
            }
            else if (Same(name, PlaylistList))
            {
                foreach (var title in ReadTitles(text))
                {
                    titles.TryAdd(AsFileName(title), title);
                }
            }
            else if (name.EndsWith(PlaylistEnding, StringComparison.OrdinalIgnoreCase))
            {
                playlists.Add((name[..^PlaylistEnding.Length], ReadIds(text)));
            }
        }

        // A file's name has an underscore wherever the playlist's has a mark a file name can't hold.
        return new(
            [.. songs.DistinctBy(song => song.VideoId)],
            [.. playlists
                .Where(list => list.Ids.Count > 0 && !Same(list.Name, WatchLater))
                .Select(list => new ExportedPlaylist(titles.GetValueOrDefault(AsFileName(list.Name), list.Name), list.Ids))
                .DistinctBy(list => list.Name)]);
    }

    private static IEnumerable<ExportedSong> ReadSongs(string text)
    {
        var rows = Rows(text);
        var (from, id) = IdColumn(rows);
        if (id < 0)
        {
            yield break;
        }

        var headings = from > 0 ? rows[from - 1] : [];
        var title = Column(headings, heading => heading.Contains("title") && !heading.Contains("album"));
        var album = Column(headings, heading => heading.Contains("album") && !heading.Contains("artist"));
        var artists = Enumerable.Range(0, headings.Count).Where(at => Heading(headings[at]).Contains("artist")).ToList();
        foreach (var row in rows.Skip(from).Where(row => IsVideoId(Cell(row, id))))
        {
            yield return new(Cell(row, id), Cell(row, title), Cell(row, album),
                string.Join(", ", artists.Select(at => Cell(row, at)).Where(artist => artist.Length > 0).Distinct()));
        }
    }

    private static IReadOnlyList<string> ReadIds(string text)
    {
        var rows = Rows(text);
        var (from, id) = IdColumn(rows);
        return id < 0 ? [] : [.. rows.Skip(from).Select(row => Cell(row, id)).Where(IsVideoId).Distinct()];
    }

    private static IEnumerable<string> ReadTitles(string text)
    {
        var rows = Rows(text);
        var title = rows.Count == 0 ? -1
            : Column(rows[0], heading => heading.Contains("playlist title") && !heading.Contains("language"));
        return title < 0 ? [] : rows.Skip(1).Select(row => Cell(row, title)).Where(name => name.Length > 0);
    }

    // The row after the one headed "Video ID"; older exports put a few lines about the playlist above it. In another
    // language the heading is unknown, and the column is the first whose cells look like ids.
    private static (int From, int Column) IdColumn(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        for (var row = 0; row < rows.Count; row++)
        {
            if (Column(rows[row], heading => heading == "video id") is >= 0 and var at)
            {
                return (row + 1, at);
            }
        }

        // The first row is headings in any language, and a heading can be eleven letters long too.
        for (var row = 1; row < rows.Count; row++)
        {
            for (var at = 0; at < rows[row].Count; at++)
            {
                if (IsVideoId(rows[row][at].Trim()) && (row + 1 == rows.Count || IsVideoId(Cell(rows[row + 1], at))))
                {
                    return (row, at);
                }
            }
        }

        return (0, -1);
    }

    private static int Column(IReadOnlyList<string> headings, Func<string, bool> isIt)
    {
        for (var at = 0; at < headings.Count; at++)
        {
            if (isIt(Heading(headings[at])))
            {
                return at;
            }
        }

        return -1;
    }

    private static string Heading(string cell) => cell.Trim().ToLowerInvariant();

    private static string Cell(IReadOnlyList<string> row, int at) => at >= 0 && at < row.Count ? row[at].Trim() : string.Empty;

    private static string FileName(string path) => path[(path.LastIndexOf('/') + 1)..];

    private static string AsFileName(string name) => string.Concat(name.Select(mark => char.IsLetterOrDigit(mark) ? mark : '_'));

    private static bool Same(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private static bool IsVideoId(string cell) => VideoId().IsMatch(cell);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}\z")]
    private static partial Regex VideoId();

    // Comma-separated, a cell in quotes free to hold commas, doubled quotes and line breaks.
    private static List<IReadOnlyList<string>> Rows(string text)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var at = 0; at < text.Length; at++)
        {
            var mark = text[at];
            if (quoted)
            {
                if (mark != '"')
                {
                    cell.Append(mark);
                }
                else if (at + 1 < text.Length && text[at + 1] == '"')
                {
                    cell.Append('"');
                    at++;
                }
                else
                {
                    quoted = false;
                }
            }
            else if (mark == '"')
            {
                quoted = true;
            }
            else if (mark == ',')
            {
                EndCell();
            }
            else if (mark == '\n')
            {
                EndRow();
            }
            else if (mark is not '\r' and not '\uFEFF')
            {
                cell.Append(mark);
            }
        }

        EndRow();
        return rows;

        void EndCell()
        {
            row.Add(cell.ToString());
            cell.Clear();
        }

        void EndRow()
        {
            EndCell();
            if (row.Any(held => held.Length > 0))
            {
                rows.Add(row);
            }

            row = [];
        }
    }
}

/// <summary>What bringing an export over would add, worked out before anything is.</summary>
/// <param name="Already">Songs of the export that are saved already.</param>
/// <param name="Gone">Songs YouTube says it no longer has, and songs uploaded rather than streamed.</param>
/// <param name="Unnamed">Songs only a playlist has, which YouTube didn't name this time. Bringing it over again adds them.</param>
public sealed record YouTubeMusicImport(
    IReadOnlyList<Track> Songs, IReadOnlyList<Playlist> Playlists, int Already, int Gone, int Unnamed)
{
    private const string PlaylistPrefix = "youtube-list:"; // not copy: an id

    public bool IsEmpty => Songs.Count == 0 && Playlists.Count == 0;

    /// <summary>Every song the export names, by Score's id: the library's and the playlists'.</summary>
    public static IReadOnlyList<string> Ids(YouTubeMusicExport export, string idPrefix) =>
        [.. export.Songs.Select(song => song.VideoId).Concat(export.Playlists.SelectMany(list => list.VideoIds))
            .Distinct().Select(id => idPrefix + id)];

    /// <param name="answers">What YouTube said of each song it was asked about, null for one it doesn't have.</param>
    /// <param name="saved">The ids saved already.</param>
    /// <param name="playlists">The playlists there now. One brought over before is left as it is.</param>
    public static YouTubeMusicImport Plan(
        YouTubeMusicExport export, string idPrefix, IReadOnlyDictionary<string, Track?> answers,
        IReadOnlySet<string> saved, IReadOnlyList<Playlist> playlists)
    {
        var listed = export.Songs.ToDictionary(song => idPrefix + song.VideoId, StringComparer.Ordinal);
        var songs = new List<Track>();
        var (already, gone, unnamed) = (0, 0, 0);
        var missing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in Ids(export, idPrefix))
        {
            var asked = answers.TryGetValue(id, out var answer);
            if (saved.Contains(id))
            {
                already++;
            }
            else if (asked && answer is null)
            {
                gone++;
                missing.Add(id);
            }
            else if (Named(id, listed.GetValueOrDefault(id), answer) is { } track)
            {
                songs.Add(track);
            }
            else
            {
                unnamed++;
            }
        }

        var there = playlists.Select(list => list.Id).ToHashSet(StringComparer.Ordinal);
        return new(songs,
            [.. export.Playlists
                .Select(list => Playlist.Manual(PlaylistPrefix + list.Name, list.Name,
                    [.. list.VideoIds.Select(id => idPrefix + id).Where(id => !missing.Contains(id))]))
                .Where(list => list.TrackIds.Count > 0 && !there.Contains(list.Id))],
            already, gone, unnamed);
    }

    // The song list's names are the music service's own; YouTube's are a video's, and alone have the length.
    private static Track? Named(string id, ExportedSong? listed, Track? answer)
    {
        var title = Either(listed?.Title, answer?.Title);
        if (title.Length == 0)
        {
            return null;
        }

        var artist = Either(listed?.Artist, answer?.ArtistName);
        return new Track(id, title, artist, Either(listed?.Album, answer?.AlbumName), artist.Split(", ")[0], 0, 1, string.Empty,
            answer?.Duration ?? TimeSpan.Zero, Availability: TrackAvailability.Streaming);
    }

    private static string Either(string? first, string? second) => string.IsNullOrWhiteSpace(first) ? second ?? string.Empty : first;

    /// <summary>What the page says it found.</summary>
    public string Found()
    {
        var words = IsEmpty ? "Everything in the export is here already."
            : $"{Counted()} to bring over.";
        if (!IsEmpty && Already > 0)
        {
            words += $" {Quantities.Count(Already, "song is", "songs are")} saved already.";
        }

        if (Gone > 0)
        {
            words += $" {Quantities.Count(Gone, "song isn’t", "songs aren’t")} on YouTube Music now, or you uploaded them, so they’re left out.";
        }

        return Unnamed == 0 ? words
            : words + $" YouTube didn’t name {Quantities.Count(Unnamed, "song", "songs")} in your playlists. Find the export again tomorrow to add them.";
    }

    public string Done() => $"{Counted()} {(Songs.Count + Playlists.Count == 1 ? "is" : "are")} in Music now. Covers come in a few at a time.";

    /// <summary>The log's line: counts only.</summary>
    public string Log() =>
        $"YOUTUBE IMPORT {Songs.Count} songs, {Playlists.Count} playlists; {Already} saved already, {Gone} gone, {Unnamed} unnamed"; // not copy: a log line

    private string Counted() => (Songs.Count, Playlists.Count) switch
    {
        (var songs, 0) => Quantities.Count(songs, "song", "songs"),
        (0, var lists) => Quantities.Count(lists, "playlist", "playlists"),
        var (songs, lists) => $"{Quantities.Count(songs, "song", "songs")} and {Quantities.Count(lists, "playlist", "playlists")}",
    };
}
