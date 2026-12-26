using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>The owner's five ways into the library, in the owner's order (Dec 2026).</summary>
public enum MusicWay
{
    Artists,
    Genres,
    Albums,
    Songs,
    Playlists,
}

/// <summary>One way in, as its clipping shows it: what it is called, how many it leads to and the picture on it.</summary>
public sealed record WayIn(MusicWay Way, int Count, string? ArtRef)
{
    public string Label => Way.ToString(); // not copy: the enum's names are the owner's words
}

/// <summary>Where a clipping lies on the page, in dp from the page's top left, and how far it is turned.</summary>
public sealed record ClippingPlace(float LeftDp, float TopDp, float WidthDp, float HeightDp, float Tilt);

/// <summary>
/// The Music tab's first page (the approved "Music" board): each way in a clipping pasted on score paper, two to a
/// row and Playlists wide along the foot. Every clipping wears a different picture from the library while it has
/// enough, so the page reads as a scrapbook rather than one cover five times.
/// </summary>
public static class MusicMenu
{
    // The board's page, and where it laid each clipping on it.
    private const float BoardWidth = 310;
    private const float BoardHeight = 530;

    private static readonly Dictionary<MusicWay, ClippingPlace> Board = new()
    {
        [MusicWay.Artists] = new(18, 22, 138, 150, -2.5f),
        [MusicWay.Genres] = new(172, 40, 126, 124, 2f),
        [MusicWay.Albums] = new(26, 220, 128, 128, 1.8f),
        [MusicWay.Songs] = new(176, 236, 120, 112, -2.2f),
        [MusicWay.Playlists] = new(38, 400, 238, 96, -1f),
    };

    /// <param name="playlists">Each playlist's tracks, in its own order.</param>
    /// <param name="photoFor">An artist's own photo, when the owner has given one.</param>
    public static IReadOnlyList<WayIn> Ways(
        MusicCatalog catalog, IReadOnlyList<IReadOnlyList<Track>> playlists, Func<string, string?> photoFor)
    {
        var artists = catalog.Artists().OrderByDescending(artist => artist.Tracks.Count).ToList();
        var genres = catalog.Genres()
            .Select(genre => catalog.TracksInGenre(genre))
            .OrderByDescending(tracks => tracks.Count)
            .ToList();
        var albums = catalog.Albums().OrderByDescending(album => album.Tracks.Count).ToList();
        var songs = catalog.Songs();

        var used = new HashSet<string>(StringComparer.Ordinal);
        string? Pick(IEnumerable<string?> candidates)
        {
            var all = candidates.Where(art => art is not null).Select(art => art!).ToList();
            var fresh = all.FirstOrDefault(art => !used.Contains(art)) ?? all.FirstOrDefault();
            if (fresh is not null)
            {
                used.Add(fresh);
            }

            return fresh;
        }

        return
        [
            new(MusicWay.Artists, artists.Count,
                Pick(artists.SelectMany(artist => Covers(artist.Tracks).Prepend(photoFor(artist.Name))))),
            new(MusicWay.Genres, genres.Count, Pick(genres.SelectMany(Covers))),
            new(MusicWay.Albums, albums.Count, Pick(albums.Select(album => album.ArtRef))),
            new(MusicWay.Songs, songs.Count, Pick(Covers(songs))),
            new(MusicWay.Playlists, playlists.Count, Pick(playlists.SelectMany(Covers).Concat(Covers(songs)))),
        ];
    }

    public static ClippingPlace Place(MusicWay way, float widthDp)
    {
        var scale = widthDp / BoardWidth;
        var board = Board[way];
        return new(board.LeftDp * scale, board.TopDp * scale, board.WidthDp * scale, board.HeightDp * scale, board.Tilt);
    }

    /// <summary>The page's height at this width, labels under the last row included.</summary>
    public static float HeightDp(float widthDp) => BoardHeight * widthDp / BoardWidth;

    private static IEnumerable<string?> Covers(IEnumerable<Track> tracks) => tracks.Select(track => track.ArtRef);
}

/// <summary>An album's words (the approved "Album" board).</summary>
public static class AlbumWords
{
    /// <summary>"Wren Abbott · 11 songs · 46 min". The year the board drew isn't kept from the tags yet.</summary>
    public static string Line(Album album) =>
        $"{album.AlbumArtist} · {Quantities.Count(album.Tracks.Count, "song")} · "
        + Quantities.Duration(TimeSpan.FromTicks(album.Tracks.Sum(track => track.Duration.Ticks)));

    /// <summary>The number beside a song: its own track number, else where it falls in the album.</summary>
    public static string Number(Track track, int index) =>
        Quantities.Number(track.TrackNumber > 0 ? track.TrackNumber : index + 1);

    /// <summary>"3:48", or nothing when the length isn't known.</summary>
    public static string Length(Track track) =>
        track.Duration > TimeSpan.Zero ? PlaybackTimeline.Elapsed(track.Duration) : string.Empty;
}

/// <summary>An artist's words (the approved "Artist" board).</summary>
public static class ArtistWords
{
    /// <summary>"4 albums · 38 songs".</summary>
    public static string Line(IReadOnlyList<Album> albums, IReadOnlyList<Track> songs) =>
        $"{Quantities.Count(albums.Count, "album")} · {Quantities.Count(songs.Count, "song")}";

    /// <summary>Where the photo beside their name came from, or, with none, whether Score is looking for one.</summary>
    public static string PhotoSource(ArtistPhotoSource? source, bool looking) => source switch
    {
        ArtistPhotoSource.Own => "Your own photo",
        ArtistPhotoSource.ArtistSite => "Photo from the artist’s own site",
        ArtistPhotoSource.Tidal => "Photo from TIDAL",
        ArtistPhotoSource.AppleMusic => "Photo from Apple Music",
        ArtistPhotoSource.Deezer => "Photo from Deezer",
        _ => looking ? "Looking for a photo of them" : "No photo of them yet",
    };

    /// <summary>A found photo can be replaced with the owner's own; their own can be changed.</summary>
    public static string PhotoAction(ArtistPhotoSource? source) =>
        source == ArtistPhotoSource.Own ? "Change the photo" : "Use my own photo";
}

/// <summary>
/// An artist's albums under their photo (the approved "Artist" board): two to a row, laid loosely, each row a little
/// out of line with the last and neighbours leaning apart, so the page scrolls as a pile of sleeves would.
/// </summary>
public static class ArtistShelf
{
    private const float BoardWidth = 310;
    private const float Tile = 118;
    private const float RowPitch = 174;

    public static ClippingPlace Place(int index, float widthDp)
    {
        var scale = widthDp / BoardWidth;
        var row = index / 2;
        var column = index % 2;
        var odd = row % 2;
        var left = column == 0 ? 22 + (8 * odd) : 160 + (6 * odd);
        var top = (row * RowPitch) + (column == 0 ? 6 : 0);
        var magnitude = 1.2f + ((index * 7 % 13) / 10f);
        var tilt = (row + column) % 2 == 0 ? -magnitude : magnitude;
        return new(left * scale, top * scale, Tile * scale, Tile * scale, tilt);
    }

    /// <summary>The shelf's height for this many albums, each title under its sleeve included.</summary>
    public static float HeightDp(int albums, float widthDp) => (albums + 1) / 2 * RowPitch * widthDp / BoardWidth;
}

/// <summary>Where an artist's own photo is kept on the phone: a name that says nothing about who it is of.</summary>
public static class ArtistPhotos
{
    public const string Folder = "artist-photos"; // not copy: a folder name

    public static string FileName(string artist)
    {
        // FNV-1a over the folded name: string.GetHashCode changes between launches.
        var hash = 2166136261u;
        foreach (var ch in artist.Trim().ToUpperInvariant())
        {
            hash = (hash ^ ch) * 16777619u;
        }

        return $"artist-{hash:x8}.jpg"; // not copy: a file name
    }
}

/// <summary>
/// The top of an album's page (the approved "Album" board): the cover taped on big at the right, the artist's photo
/// smaller and lower at the left, overlapping the page's top stave.
/// </summary>
public static class AlbumHead
{
    private const float BoardWidth = 310;

    public static ClippingPlace Cover(float widthDp) => Scaled(new(134, 14, 164, 164, 2.4f), widthDp);

    public static ClippingPlace Artist(float widthDp) => Scaled(new(24, 60, 96, 112, -2.5f), widthDp);

    public static float HeightDp(float widthDp) => 204 * widthDp / BoardWidth;

    internal static ClippingPlace Scaled(ClippingPlace board, float widthDp, float boardWidth = BoardWidth)
    {
        var scale = widthDp / boardWidth;
        return new(board.LeftDp * scale, board.TopDp * scale, board.WidthDp * scale, board.HeightDp * scale, board.Tilt);
    }
}

/// <summary>The top of an artist's page (the approved "Artist" board): their photo, held by two strips of tape, and
/// beside it where the photo came from and how to change it.</summary>
public static class ArtistHead
{
    private const float BoardWidth = 310;

    public static ClippingPlace Photo(float widthDp) => AlbumHead.Scaled(new(22, 6, 176, 210, -2f), widthDp);

    /// <summary>The words beside the photo: their left edge and width.</summary>
    public static (float LeftDp, float WidthDp) Words(float widthDp) => (210 * widthDp / BoardWidth, 92 * widthDp / BoardWidth);

    /// <summary>Where the albums begin under it.</summary>
    public static float ShelfTopDp(float widthDp) => 240 * widthDp / BoardWidth;
}
