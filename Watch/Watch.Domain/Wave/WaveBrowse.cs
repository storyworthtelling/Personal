using Storyworthtelling.Time;

namespace Watch.Domain.Wave;

/// <summary>What a row of browse opens.</summary>
public enum BrowseKind
{
    Home,

    /// <summary>Search by voice: the system's dictation, then <see cref="WaveSearch"/>.</summary>
    Search,

    Playlists,
    Artists,
    Albums,
    Genres,
    Songs,

    /// <summary>Every show the owner follows.</summary>
    Shows,

    /// <summary>The queue after what plays, its medium by name in <see cref="BrowseTarget.Key"/> (mock: Podcasts).</summary>
    UpNext,

    /// <summary>One artist's songs, by the artist's name.</summary>
    Artist,

    /// <summary>One album's songs, by its name and its artist's (<see cref="BrowseTarget.Second"/>).</summary>
    Album,

    Genre,

    /// <summary>One playlist, by its id.</summary>
    Playlist,

    /// <summary>One show's episodes, by its id.</summary>
    Show,

    /// <summary>A song, by its id: its choices.</summary>
    Track,

    /// <summary>An episode, by its id: its choices.</summary>
    Episode,

    /// <summary>Match your steps: cadence tempo, turned on and off (P14 C5).</summary>
    Tempo,
}

/// <summary>Where a row leads: a list, or one song's or episode's choices.</summary>
public sealed record BrowseTarget(BrowseKind Kind, string Key = "", string Second = "");

/// <summary>One row: its words, a quieter line under them (or none), and where it leads.</summary>
public sealed record BrowseRow(string Label, string? Detail, BrowseTarget Target);

/// <summary>
/// One page of browse: its heading, its rows, and, for a list of songs or episodes, which queue it plays into and its items in
/// order (a tap on one plays the list from it). <see cref="Empty"/> is the sentence for a list with nothing in it.
/// </summary>
public sealed record BrowsePage(string Heading, IReadOnlyList<BrowseRow> Rows, WaveMedium? Medium, IReadOnlyList<string> Items, string? Empty);

/// <summary>What the owner can do with a song or an episode (P14 C4).</summary>
public enum ItemChoice
{
    Play,
    PlayNext,
    AddToEnd,

    /// <summary>Out of the queue, undo-first (Up next only).</summary>
    Remove,
}

/// <summary>One song's or episode's page: its words, its queue, and its choices.</summary>
public sealed record ItemPage(string Id, string Title, string Artist, WaveMedium Medium, IReadOnlyList<ItemChoice> Choices);

/// <summary>
/// Browse on the wrist (P14 C4, W-6.1.6, A19; mock: Browse): Search by voice, then playlists, artists, albums, genres and songs,
/// and the queue's Up next and the podcasts after them, read from the library the wrist holds (<see cref="LibraryShelves"/>).
/// Artists and albums sort by name without a leading "The", whatever the case, a missing name last under its own words
/// ("Unknown artist"); an artist's songs run album by album in track order, an album's in disc and track order, a genre's by
/// artist, songs by title, a playlist in its own order (an id the library doesn't hold dropped), shows and their episodes
/// newest first. Nothing on a row says where a song lives (A73).
/// </summary>
public static class WaveBrowse
{
    private static readonly IReadOnlyList<ItemChoice> Choices = [ItemChoice.Play, ItemChoice.PlayNext, ItemChoice.AddToEnd];

    /// <summary>Browse's first page (mock: Browse), with Up next, the podcasts and Match your steps after the songs.</summary>
    public static BrowsePage Home() => new(
        string.Empty,
        [
            Row(WaveWords.SearchByVoice, BrowseKind.Search),
            Row(WaveWords.Playlists, BrowseKind.Playlists),
            Row(WaveWords.Artists, BrowseKind.Artists),
            Row(WaveWords.Albums, BrowseKind.Albums),
            Row(WaveWords.Genres, BrowseKind.Genres),
            Row(WaveWords.Songs, BrowseKind.Songs),
            new BrowseRow(WaveWords.UpNext, null, new BrowseTarget(BrowseKind.UpNext, nameof(WaveMedium.Music))),
            new BrowseRow(WaveWords.Podcasts, null, new BrowseTarget(BrowseKind.UpNext, nameof(WaveMedium.Podcast))),
            Row(WaveWords.MatchSteps, BrowseKind.Tempo),
        ],
        null,
        [],
        null);

    /// <summary>The page a row leads to.</summary>
    public static BrowsePage Open(LibraryShelves shelves, BrowseTarget target) => target.Kind switch
    {
        BrowseKind.Home => Home(),
        BrowseKind.Playlists => List(WaveWords.Playlists, shelves.Playlists.Select(list => PlaylistRow(shelves, list)).ToList()),
        BrowseKind.Artists => List(WaveWords.Artists, Artists(shelves.Tracks)),
        BrowseKind.Albums => List(WaveWords.Albums, Albums(shelves.Tracks)),
        BrowseKind.Genres => List(WaveWords.Genres, Genres(shelves.Tracks)),
        BrowseKind.Songs => Songs(WaveWords.Songs, shelves.Tracks.OrderBy(track => Key(Title(track)), StringComparer.Ordinal), ArtistOf),
        BrowseKind.Shows => List(WaveWords.AllShows, Shows(shelves.Episodes)),
        BrowseKind.Artist => Songs(target.Key, shelves.Tracks
            .Where(track => ArtistOf(track) == target.Key)
            .OrderBy(track => Key(AlbumOf(track)), StringComparer.Ordinal).ThenBy(track => track.Disc).ThenBy(track => track.Number)
            .ThenBy(track => Key(Title(track)), StringComparer.Ordinal), AlbumOf),
        BrowseKind.Album => Songs(target.Key, shelves.Tracks
            .Where(track => AlbumOf(track) == target.Key && AlbumArtistOf(track) == target.Second)
            .OrderBy(track => track.Disc).ThenBy(track => track.Number).ThenBy(track => Key(Title(track)), StringComparer.Ordinal), null),
        BrowseKind.Genre => Songs(target.Key, shelves.Tracks
            .Where(track => GenreOf(track) == target.Key)
            .OrderBy(track => Key(ArtistOf(track)), StringComparer.Ordinal).ThenBy(track => Key(AlbumOf(track)), StringComparer.Ordinal)
            .ThenBy(track => track.Disc).ThenBy(track => track.Number), ArtistOf),
        BrowseKind.Playlist => Playlist(shelves, target.Key),
        BrowseKind.Show => Show(shelves, target.Key),
        _ => List(string.Empty, []),
    };

    /// <summary>A song's or an episode's page, or null when the library holds no such item.</summary>
    public static ItemPage? Item(LibraryShelves shelves, string id)
    {
        if (shelves.Tracks.FirstOrDefault(track => track.Id == id) is { } track)
        {
            return new ItemPage(id, Title(track), ArtistOf(track), WaveMedium.Music, Choices);
        }
        if (shelves.Episodes.FirstOrDefault(episode => episode.Id == id) is { } episode)
        {
            return new ItemPage(id, Title(episode.Title), ShowOf(episode), WaveMedium.Podcast, Choices);
        }
        return null;
    }

    // ---- rows the search shares ----

    internal static IReadOnlyList<BrowseRow> Artists(IEnumerable<WaveTrack> tracks) =>
        tracks.GroupBy(ArtistOf)
            .OrderBy(group => group.Key == WaveWords.UnknownArtist).ThenBy(group => Key(group.Key), StringComparer.Ordinal)
            .Select(group => new BrowseRow(group.Key, Quantities.Count(group.Count(), "song"), new BrowseTarget(BrowseKind.Artist, group.Key)))
            .ToList();

    internal static IReadOnlyList<BrowseRow> Albums(IEnumerable<WaveTrack> tracks) =>
        tracks.GroupBy(track => (Album: AlbumOf(track), Artist: AlbumArtistOf(track)))
            .OrderBy(group => group.Key.Album == WaveWords.UnknownAlbum).ThenBy(group => Key(group.Key.Album), StringComparer.Ordinal)
            .ThenBy(group => Key(group.Key.Artist), StringComparer.Ordinal)
            .Select(group => new BrowseRow(group.Key.Album, group.Key.Artist, new BrowseTarget(BrowseKind.Album, group.Key.Album, group.Key.Artist)))
            .ToList();

    internal static BrowseRow PlaylistRow(LibraryShelves shelves, WavePlaylist list) =>
        new(Named(list.Name), Quantities.Count(Resolved(shelves, list).Count, "song"), new BrowseTarget(BrowseKind.Playlist, list.Id));

    internal static IReadOnlyList<BrowseRow> Shows(IEnumerable<WaveEpisode> episodes) =>
        episodes.GroupBy(episode => episode.Show)
            .OrderByDescending(group => group.Max(episode => episode.Published))
            .Select(group => new BrowseRow(ShowOf(group.First()), Quantities.Count(group.Count(), "episode"), new BrowseTarget(BrowseKind.Show, group.Key)))
            .ToList();

    internal static BrowseRow TrackRow(WaveTrack track, Func<WaveTrack, string>? detail) =>
        new(Title(track), detail?.Invoke(track), new BrowseTarget(BrowseKind.Track, track.Id));

    internal static BrowseRow EpisodeRow(WaveEpisode episode, bool withShow)
    {
        var detail = episode.Played ? WaveWords.Heard : episode.Length > TimeSpan.Zero ? Quantities.Duration(episode.Length) : null;
        return new BrowseRow(Title(episode.Title), withShow ? ShowOf(episode) : detail, new BrowseTarget(BrowseKind.Episode, episode.Id));
    }

    // ---- a track's names, as the rows say them ----

    internal static string ArtistOf(WaveTrack track) =>
        !string.IsNullOrWhiteSpace(track.Artist) ? track.Artist.Trim()
        : !string.IsNullOrWhiteSpace(track.AlbumArtist) ? track.AlbumArtist.Trim()
        : WaveWords.UnknownArtist;

    internal static string AlbumOf(WaveTrack track) => string.IsNullOrWhiteSpace(track.Album) ? WaveWords.UnknownAlbum : track.Album.Trim();

    internal static string AlbumArtistOf(WaveTrack track) => string.IsNullOrWhiteSpace(track.AlbumArtist) ? ArtistOf(track) : track.AlbumArtist.Trim();

    internal static string GenreOf(WaveTrack track) => string.IsNullOrWhiteSpace(track.Genre) ? WaveWords.UnknownGenre : track.Genre.Trim();

    internal static string Title(WaveTrack track) => Title(track.Title);

    internal static string ShowOf(WaveEpisode episode) => Named(episode.ShowTitle);

    // A name sorted as it is read: whatever the case, and without a leading "The".
    internal static string Key(string name)
    {
        var key = name.Trim().ToLowerInvariant();
        return key.StartsWith("the ", StringComparison.Ordinal) ? key[4..] : key;
    }

    private static string Title(string title) => string.IsNullOrWhiteSpace(title) ? WaveWords.Untitled : title.Trim();

    private static string Named(string name) => string.IsNullOrWhiteSpace(name) ? WaveWords.Untitled : name.Trim();

    private static IReadOnlyList<BrowseRow> Genres(IEnumerable<WaveTrack> tracks) =>
        tracks.GroupBy(GenreOf)
            .OrderBy(group => group.Key == WaveWords.UnknownGenre).ThenBy(group => Key(group.Key), StringComparer.Ordinal)
            .Select(group => new BrowseRow(group.Key, Quantities.Count(group.Count(), "song"), new BrowseTarget(BrowseKind.Genre, group.Key)))
            .ToList();

    private static IReadOnlyList<WaveTrack> Resolved(LibraryShelves shelves, WavePlaylist list)
    {
        var byId = shelves.Tracks.GroupBy(track => track.Id, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        return list.Tracks.Where(byId.ContainsKey).Select(id => byId[id]).ToList();
    }

    private static BrowsePage Playlist(LibraryShelves shelves, string id)
    {
        var list = shelves.Playlists.FirstOrDefault(playlist => playlist.Id == id);
        return list is null ? List(string.Empty, []) : Songs(Named(list.Name), Resolved(shelves, list), ArtistOf);
    }

    private static BrowsePage Show(LibraryShelves shelves, string id)
    {
        var episodes = shelves.Episodes.Where(episode => episode.Show == id).OrderByDescending(episode => episode.Published).ToList();
        var heading = episodes.Count > 0 ? ShowOf(episodes[0]) : string.Empty;
        var rows = episodes.Select(episode => EpisodeRow(episode, withShow: false)).ToList();
        return new BrowsePage(heading, rows, WaveMedium.Podcast, episodes.Select(episode => episode.Id).ToList(), rows.Count == 0 ? WaveWords.LibraryEmpty : null);
    }

    private static BrowsePage Songs(string heading, IEnumerable<WaveTrack> tracks, Func<WaveTrack, string>? detail)
    {
        var list = tracks.ToList();
        var rows = list.Select(track => TrackRow(track, detail)).ToList();
        return new BrowsePage(heading, rows, WaveMedium.Music, list.Select(track => track.Id).ToList(), rows.Count == 0 ? WaveWords.LibraryEmpty : null);
    }

    private static BrowsePage List(string heading, IReadOnlyList<BrowseRow> rows) =>
        new(heading, rows, null, [], rows.Count == 0 ? WaveWords.LibraryEmpty : null);

    private static BrowseRow Row(string label, BrowseKind kind) => new(label, null, new BrowseTarget(kind));
}
