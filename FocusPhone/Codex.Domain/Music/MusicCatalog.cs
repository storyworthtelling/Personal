namespace Codex.Domain.Music;

/// <summary>
/// The iPod-style hierarchy over the library: Songs, Albums, Artists, Genres —
/// all derived purely from the track tags, so it is fully unit-testable. Grouping uses the tracks' Display*
/// fallbacks, so untagged files land under Unknown Artist/Album rather than
/// vanishing, and compilations stay together under their album artist.
/// </summary>
public class MusicCatalog
{
    private static readonly StringComparer Name = StringComparer.OrdinalIgnoreCase;

    private readonly List<Track> tracks;

    // A catalog never changes, and a page asks for these several times each time it is drawn.
    private IReadOnlyList<Track>? songs;
    private IReadOnlyList<Album>? albums;
    private IReadOnlyList<Artist>? artists;
    private IReadOnlyList<string>? genres;
    private Dictionary<string, Track>? byId;
    private Dictionary<string, string>? artById;

    public MusicCatalog(IEnumerable<Track> tracks) => this.tracks = [.. tracks];

    /// <summary>
    /// A song's cover by its id: its own, else the first its album has. Null for an id the library does not hold
    /// (an episode, say). Built once per catalog, since a catalog never changes.
    /// </summary>
    public string? ArtRefFor(string? id)
    {
        if (id is null)
        {
            return null;
        }

        artById ??= Albums()
            .SelectMany(album => album.Tracks.Select(track => (track.Id, Art: track.ArtRef ?? album.ArtRef)))
            .Where(entry => entry.Art is not null)
            .GroupBy(entry => entry.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Art!, StringComparer.Ordinal);
        return artById.GetValueOrDefault(id);
    }

    /// <summary>The song with this id, or null.</summary>
    public Track? Song(string id) =>
        (byId ??= tracks.DistinctBy(track => track.Id).ToDictionary(track => track.Id, StringComparer.Ordinal)).GetValueOrDefault(id);

    public IReadOnlyList<Track> Songs() => songs ??=
        [.. tracks.OrderBy(track => track.DisplayTitle, Name)];

    public IReadOnlyList<Album> Albums() => albums ??=
        [.. tracks
            .GroupBy(track => (Artist: track.DisplayAlbumArtist, Album: track.DisplayAlbum))
            .Select(group => new Album(
                group.Key.Album,
                group.Key.Artist,
                InAlbumOrder(group),
                group.Select(track => track.ArtRef).FirstOrDefault(art => art is not null)))
            .OrderBy(album => album.AlbumArtist, Name)
            .ThenBy(album => album.Name, Name)];

    public IReadOnlyList<Artist> Artists() => artists ??=
        [.. tracks
            .GroupBy(track => track.DisplayArtist)
            .Select(group => new Artist(group.Key, InAlbumOrder(group)))
            .OrderBy(artist => artist.Name, Name)];

    public IReadOnlyList<string> Genres() => genres ??=
        [.. tracks.Select(track => track.DisplayGenre).Distinct(Name).OrderBy(genre => genre, Name)];

    // ---- Scoped selections (feed the shuffle planner) ----

    public IReadOnlyList<Track> TracksByArtist(string artistName) =>
        InAlbumOrder(tracks.Where(track => Name.Equals(track.DisplayArtist, artistName)));

    /// <summary>
    /// This artist's tracks, grouped into albums — the same grouping <see cref="Albums"/> uses,
    /// scoped to what <see cref="TracksByArtist"/> returns rather than to the album's own
    /// AlbumArtist tag, since a track's performing artist and its album's artist tag are not
    /// always the same (a compilation, a guest spot). Tapping an artist used to fall straight to
    /// a flat, unbrowsable song list; this is what lets it open into the same album screen
    /// Albums itself uses instead.
    /// </summary>
    public IReadOnlyList<Album> AlbumsByArtist(string artistName) =>
        [.. TracksByArtist(artistName)
            .GroupBy(track => (Artist: track.DisplayAlbumArtist, Album: track.DisplayAlbum))
            .Select(group => new Album(
                group.Key.Album,
                group.Key.Artist,
                InAlbumOrder(group),
                group.Select(track => track.ArtRef).FirstOrDefault(art => art is not null)))
            .OrderBy(album => album.Name, Name)];

    public IReadOnlyList<Track> TracksInGenre(string genre) =>
        InAlbumOrder(tracks.Where(track => Name.Equals(track.DisplayGenre, genre)));

    public IReadOnlyList<Track> TracksInAlbum(string albumArtist, string albumName) =>
        InAlbumOrder(tracks.Where(track =>
            Name.Equals(track.DisplayAlbumArtist, albumArtist)
            && Name.Equals(track.DisplayAlbum, albumName)));

    private static List<Track> InAlbumOrder(IEnumerable<Track> group) =>
        [.. group
            .OrderBy(track => track.DiscNumber)
            .ThenBy(track => track.TrackNumber)
            .ThenBy(track => track.DisplayTitle, Name)];
}
