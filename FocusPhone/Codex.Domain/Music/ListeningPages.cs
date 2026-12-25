using Codex.Domain.Design;
using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>What a line on a song's long-press card does.</summary>
public enum SongAct
{
    PlayNext,
    AddToEnd,
    Radio,
    GoToArtist,
}

/// <summary>One line on a song's card: what it does, its words, and whether it leads.</summary>
public sealed record SongCardLine(SongAct Act, string Words, bool Lead);

/// <summary>
/// Every song's long press (the Score card's approved board 3, Dec 2026): on an album, an artist, a playlist or a
/// search, the same four, with the radio leading.
/// </summary>
public static class SongCard
{
    public static IReadOnlyList<SongCardLine> For(Track track) =>
    [
        new(SongAct.PlayNext, "Play next", false),
        new(SongAct.AddToEnd, "Add to the end of the queue", false),
        new(SongAct.Radio, "Start a radio from this song", true),
        new(SongAct.GoToArtist, $"Go to {track.DisplayArtist}", false),
    ];
}

/// <summary>What a search of the library found, in the board's groups.</summary>
public sealed record LibraryFinds(IReadOnlyList<Track> Songs, IReadOnlyList<Album> Albums, IReadOnlyList<Artist> Artists)
{
    public static readonly LibraryFinds None = new([], [], []);

    public bool IsEmpty => Songs.Count == 0 && Albums.Count == 0 && Artists.Count == 0;
}

/// <summary>
/// Search (the approved board 5): songs by their title, artist or album, albums by their name or artist, artists by
/// name, each the filter's own matching (case and accents ignored). A long search is cut to a screen or two.
/// </summary>
public static class LibrarySearch
{
    public const int MostSongs = 40;
    public const int MostAlbums = 12;
    public const int MostArtists = 8;

    public static LibraryFinds Find(MusicCatalog catalog, string? query)
    {
        var words = query?.Trim() ?? string.Empty;
        if (words.Length == 0)
        {
            return LibraryFinds.None;
        }

        return new(
            [.. catalog.Songs()
                .Where(track => FilterMatch.MatchesAny(words, track.DisplayTitle, track.DisplayArtist, track.DisplayAlbum))
                .Take(MostSongs)],
            [.. catalog.Albums()
                .Where(album => FilterMatch.MatchesAny(words, album.Name, album.AlbumArtist))
                .Take(MostAlbums)],
            [.. catalog.Artists()
                .Where(artist => FilterMatch.MatchesAny(words, artist.Name))
                .Take(MostArtists)]);
    }
}

/// <summary>A search result's quiet line.</summary>
public static class SearchWords
{
    /// <summary>"Wren Abbott · 4:05".</summary>
    public static string Song(Track track) =>
        track.Duration > TimeSpan.Zero
            ? $"{track.DisplayArtist} · {PlaybackTimeline.Elapsed(track.Duration)}"
            : track.DisplayArtist;

    /// <summary>"Wren Abbott · 11 songs".</summary>
    public static string Album(Album album) => $"{album.AlbumArtist} · {Quantities.Count(album.Tracks.Count, "song")}";

    /// <summary>The page's quiet line.</summary>
    public const string Line = "Songs, albums and artists in your library";

    public const string Empty = "Type a song, an album or an artist.";
}

/// <summary>
/// The Play next chip beside a result (board 5): it says In the queue once every song of it is queued, which is the
/// whole confirmation, and the dog-ear's Undo takes it out again.
/// </summary>
public static class QueueChip
{
    public const string PlayNext = "Play next";
    public const string InTheQueue = "In the queue";

    public static bool Queued(IReadOnlyList<Track> tracks, IReadOnlyCollection<string> queued) =>
        tracks.Count > 0 && tracks.All(track => queued.Contains(track.Id));

    public static string Words(IReadOnlyList<Track> tracks, IReadOnlyCollection<string> queued) =>
        Queued(tracks, queued) ? InTheQueue : PlayNext;

    /// <summary>The dog-ear's sentence: "Harbour Light plays next."</summary>
    public static string Notice(string what) => $"{what} plays next.";
}

/// <summary>One numbered song on a playlist's page.</summary>
public sealed record PlaylistRow(string Number, string Title, string Who, string Length);

/// <summary>
/// A playlist opened before it plays (the approved board 6): three of its covers taped across the top, its line, then
/// its songs numbered with who and how long. A rules playlist is worked out as it opens.
/// </summary>
public static class PlaylistPage
{
    private const float BoardWidth = 310;

    // The board's three covers, each 96 square, from 22 in.
    private static readonly ClippingPlace[] Board =
    [
        new(22, 14, 96, 96, -5),
        new(94, 4, 96, 96, 3),
        new(164, 20, 96, 96, -2),
    ];

    public static string Line(Playlist playlist, IReadOnlyList<Track> tracks)
    {
        var line = $"{Quantities.Count(tracks.Count, "song")} · "
            + Quantities.Duration(TimeSpan.FromTicks(tracks.Sum(track => track.Duration.Ticks)));
        var made = playlist.Kind switch
        {
            PlaylistKind.Rules => " · made from rules",
            PlaylistKind.Generated => " · made from an idea",
            _ => string.Empty,
        };
        return line + made + (playlist.From is { } from ? $" · from {from}" : string.Empty);
    }

    /// <summary>Up to three different covers, in the playlist's order.</summary>
    public static IReadOnlyList<string> Covers(IReadOnlyList<Track> tracks) =>
        [.. tracks.Select(track => track.ArtRef).OfType<string>().Where(art => art.Length > 0).Distinct().Take(Board.Length)];

    public static ClippingPlace Cover(int index, float widthDp) => AlbumHead.Scaled(Board[index], widthDp, BoardWidth);

    public static float HeightDp(float widthDp) => 150 * widthDp / BoardWidth;

    public static PlaylistRow Row(Track track, int index) =>
        new(Quantities.Number(index + 1), track.DisplayTitle, track.DisplayArtist, AlbumWords.Length(track));
}
