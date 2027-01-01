using Codex.Domain.Audio;
using Codex.Domain.Music;
using Storyworthtelling.Time;

namespace Codex.Domain.Car;

/// <summary>
/// Score's pages in the car (the owner's approved boards 1 to 3, Jan 2027): three tabs, Now Playing, Music and Podcasts,
/// and the pages under them. Android Auto draws them; this says what is on each, in what order and under which heading.
/// </summary>
public static class CarBrowse
{
    /// <summary>How much of the queue Now Playing shows.</summary>
    public const int MostUpNext = 12;

    /// <summary>How many of the newest episodes Podcasts leads with.</summary>
    public const int MostNewest = 12;

    public const string LeftOff = "Where you left off";
    public const string UpNext = "Up next";
    public const string Playlists = "Playlists";
    public const string Library = "Library";
    public const string Newest = "Newest first";
    public const string Shows = "Your shows";

    public static IReadOnlyList<CarItem> Children(CarShelf shelf, string id)
    {
        var (kind, rest) = CarIds.Read(id);
        return kind switch
        {
            CarIds.Root => Tabs,
            CarIds.NowPlaying => NowPlaying(shelf),
            CarIds.Music => Music(shelf),
            CarIds.Podcasts => Podcasts(shelf),
            CarIds.Artists => Artists(shelf),
            CarIds.Albums => [.. shelf.Catalog.Albums().Select(Row).OfType<CarItem>()],
            CarIds.Genres => Genres(shelf),
            CarIds.Artist => Artist(shelf, rest),
            CarIds.Album or CarIds.Playlist or CarIds.Genre => Songs(Tracks(shelf, id), id),
            CarIds.Show => Show(shelf, rest),
            _ => [],
        };
    }

    private static readonly IReadOnlyList<CarItem> Tabs =
    [
        new(CarIds.NowPlaying, "Now Playing", Opens: true, Mark: CarMark.Playing),
        new(CarIds.Music, "Music", Opens: true, Mark: CarMark.Music),
        new(CarIds.Podcasts, "Podcasts", Opens: true, Mark: CarMark.Podcasts),
    ];

    /// <summary>What a search found: songs, albums, artists, playlists and shows, the library's own matching.</summary>
    public static IReadOnlyList<CarItem> Search(CarShelf shelf, string? query)
    {
        var words = query?.Trim() ?? string.Empty;
        if (words.Length == 0)
        {
            return [];
        }

        var found = LibrarySearch.Find(shelf.Catalog, words);
        return
        [
            .. shelf.Playlists.Where(list => Design.FilterMatch.Matches(list.Name, words))
                .Select(list => Row(shelf, list)).OfType<CarItem>().Select(item => item with { Group = Playlists }),
            .. found.Artists.Where(artist => artist.Tracks.Any(track => track.IsPlayable))
                .Select(artist => Row(artist) with { Group = "Artists" }),
            .. found.Albums.Select(Row).OfType<CarItem>().Select(item => item with { Group = "Albums" }),
            .. Songs(CarShelf.Playable(found.Songs), page: null).Select(item => item with { Group = "Songs" }),
            .. ShowRows(shelf).Where(item => Design.FilterMatch.Matches(item.Title, words))
                .Select(item => item with { Group = Shows }),
        ];
    }

    /// <summary>The songs a page holds, in its order: an album, a playlist, an artist or a genre.</summary>
    public static IReadOnlyList<Track> Tracks(CarShelf shelf, string? page)
    {
        var (kind, rest) = CarIds.Read(page ?? string.Empty);
        switch (kind)
        {
            case CarIds.Album:
                var (artist, name) = CarIds.Split(rest);
                return CarShelf.Playable(shelf.Catalog.TracksInAlbum(artist, name));
            case CarIds.Playlist:
                return shelf.Playlists.FirstOrDefault(list => list.Id == rest) is { } playlist
                    ? CarShelf.Playable(playlist.Tracks(shelf.Songs))
                    : [];
            case CarIds.Artist:
                return CarShelf.Playable(shelf.Catalog.TracksByArtist(rest));
            case CarIds.Genre:
                return CarShelf.Playable(shelf.Catalog.TracksInGenre(rest));
            case CarIds.ShuffleAll:
                return shelf.Songs;
            default:
                return [];
        }
    }

    // ---- Now Playing (board 1) ----

    private static IReadOnlyList<CarItem> NowPlaying(CarShelf shelf)
    {
        var music = CarStarts.Place(shelf, CarSide.Music);
        var podcasts = CarStarts.Place(shelf, CarSide.Podcasts);
        var items = new List<CarItem>();
        if (music is { } song)
        {
            items.Add(LeftOffSong(shelf, song));
        }
        if (podcasts is { } episode)
        {
            items.Add(LeftOffEpisode(shelf, episode));
        }

        var side = CarStarts.LastSide(shelf);
        if ((side == CarSide.Music ? music : podcasts) is not { } place)
        {
            return items;
        }
        items.AddRange(place.Queue.Skip(place.Index + 1).Take(MostUpNext).Select(id => side == CarSide.Music
            ? Row(shelf.Song(id)!, CarIds.Of(CarIds.UpNext, id)) with { Group = UpNext }
            : Row(shelf, shelf.Episode(id)!) with { Id = CarIds.Of(CarIds.UpNext, id), Group = UpNext }));
        return items;
    }

    private static CarItem LeftOffSong(CarShelf shelf, CarPlace place)
    {
        var track = shelf.Song(place.Queue[place.Index])!;
        return new(
            CarIds.Of(CarIds.Resume, nameof(CarSide.Music)),
            track.DisplayTitle,
            $"Music · song {Quantities.Number(place.Index + 1)} of {Quantities.Number(place.Queue.Count)}",
            Art: CarArt.Song(track.Id),
            Group: LeftOff,
            Heard: Heard(shelf, track.Id, track.Duration));
    }

    private static CarItem LeftOffEpisode(CarShelf shelf, CarPlace place)
    {
        var episode = shelf.Episode(place.Queue[place.Index])!;
        var known = shelf.Progress.FirstOrDefault(entry => entry.MediaId == episode.Id);
        var length = known?.Duration ?? episode.Duration;
        var left = length - (known?.Position ?? TimeSpan.Zero);
        return new(
            CarIds.Of(CarIds.Resume, nameof(CarSide.Podcasts)),
            episode.Title,
            left is { } still && still > TimeSpan.Zero ? $"Podcast · {Quantities.Duration(still)} left" : "Podcast",
            Art: CarArt.Show(episode.FeedId),
            Group: LeftOff,
            Heard: Heard(shelf, episode.Id, length));
    }

    private static double? Heard(CarShelf shelf, string id, TimeSpan? length) =>
        shelf.Progress.FirstOrDefault(entry => entry.MediaId == id) is { } entry
        && (entry.Duration ?? length) is { } whole && whole > TimeSpan.Zero && !entry.IsComplete
            ? Math.Clamp(entry.Position / whole, 0, 1)
            : null;

    // ---- Music (board 2) ----

    private static IReadOnlyList<CarItem> Music(CarShelf shelf)
    {
        List<CarItem> items = [.. shelf.Playlists.Select(list => Row(shelf, list)).OfType<CarItem>()
            .Select(item => item with { Group = Playlists })];
        if (shelf.Songs.Count > 0)
        {
            items.Add(new(CarIds.Artists, "Artists", Opens: true, Group: Library, Look: CarLook.Mark, Mark: CarMark.Artists));
            items.Add(new(CarIds.Albums, "Albums", Opens: true, Group: Library, Look: CarLook.Mark, Mark: CarMark.Albums));
            items.Add(new(CarIds.Genres, "Genres", Opens: true, Group: Library, Look: CarLook.Mark, Mark: CarMark.Genres));
            items.Add(new(CarIds.ShuffleAll, "Shuffle all", Group: Library, Mark: CarMark.Music));
        }
        return items;
    }

    private static IReadOnlyList<CarItem> Artists(CarShelf shelf) =>
        [.. shelf.Catalog.Artists().Where(artist => artist.Tracks.Any(track => track.IsPlayable)).Select(Row)];

    private static IReadOnlyList<CarItem> Artist(CarShelf shelf, string name)
    {
        var page = CarIds.Of(CarIds.Artist, name);
        var tracks = Tracks(shelf, page);
        return tracks.Count == 0 ? [] :
        [
            ShuffleRow(page, tracks),
            .. shelf.Catalog.AlbumsByArtist(name).Select(Row).OfType<CarItem>(),
        ];
    }

    private static IReadOnlyList<CarItem> Genres(CarShelf shelf) =>
        [.. shelf.Songs.GroupBy(track => track.DisplayGenre, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .Select(group => new CarItem(
                CarIds.Of(CarIds.Genre, group.Key), group.Key, Quantities.Count(group.Count(), "song"), Opens: true,
                Art: CarArt.Song(group.First().Id), Look: CarLook.Grid))];

    private static IReadOnlyList<CarItem> Songs(IReadOnlyList<Track> tracks, string? page)
    {
        var rows = tracks.Select(track => Row(track, page is null
            ? CarIds.Of(CarIds.Song, track.Id)
            : CarIds.Of(CarIds.Song, track.Id, page)));
        return page is null || tracks.Count < 2 ? [.. rows] : [ShuffleRow(page, tracks), .. rows];
    }

    private static CarItem ShuffleRow(string page, IReadOnlyList<Track> tracks) => new(
        CarIds.Of(CarIds.Shuffle, page), "Shuffle", Quantities.Count(tracks.Count, "song"), Art: CarArt.Song(tracks[0].Id));

    private static CarItem Row(Track track, string id) => new(
        id, track.DisplayTitle, SearchWords.Song(track), Art: CarArt.Song(track.Id));

    private static CarItem Row(Artist artist) => new(
        CarIds.Of(CarIds.Artist, artist.Name), artist.Name,
        Quantities.Count(artist.Tracks.Count(track => track.IsPlayable), "song"), Opens: true,
        Art: CarArt.Artist(artist.Name), Look: CarLook.Grid);

    private static CarItem? Row(Album album) => album.Tracks.FirstOrDefault(track => track.IsPlayable) is not { } first ? null
        : new(CarIds.Of(CarIds.Album, album.AlbumArtist, album.Name), album.Name, album.AlbumArtist, Opens: true,
            Art: CarArt.Song(first.Id), Look: CarLook.Grid);

    private static CarItem? Row(CarShelf shelf, Playlist playlist)
    {
        var id = CarIds.Of(CarIds.Playlist, playlist.Id);
        var tracks = Tracks(shelf, id);
        return tracks.Count == 0 ? null
            : new(id, playlist.Name, Quantities.Count(tracks.Count, "song"), Opens: true,
                Art: CarArt.Song((tracks.FirstOrDefault(track => !string.IsNullOrEmpty(track.ArtRef)) ?? tracks[0]).Id),
                Look: CarLook.Grid);
    }

    // ---- Podcasts (board 3) ----

    private static IReadOnlyList<CarItem> Podcasts(CarShelf shelf) =>
    [
        .. Subscribed(shelf).Where(episode => !shelf.Done.Contains(episode.Id))
            .OrderByDescending(episode => episode.PublishedUtc).Take(MostNewest)
            .Select(episode => Row(shelf, episode) with { Group = Newest }),
        .. ShowRows(shelf),
    ];

    private static IEnumerable<CarItem> ShowRows(CarShelf shelf)
    {
        var episodes = Subscribed(shelf).ToLookup(episode => episode.FeedId, StringComparer.Ordinal);
        return shelf.Shows.OrderBy(show => show.SortOrder).Where(show => episodes[show.FeedUrl].Any()).Select(show =>
        {
            var fresh = episodes[show.FeedUrl].Count(episode => !shelf.Done.Contains(episode.Id));
            return new CarItem(
                CarIds.Of(CarIds.Show, show.FeedUrl), show.Title,
                fresh == 0 ? "All played" : $"{Quantities.Number(fresh)} new", Opens: true,
                Art: CarArt.Show(show.FeedUrl), Group: Shows, Look: CarLook.Grid);
        });
    }

    private static IReadOnlyList<CarItem> Show(CarShelf shelf, string feedId) =>
        [.. Subscribed(shelf).Where(episode => episode.FeedId == feedId)
            .OrderBy(episode => shelf.Done.Contains(episode.Id)).ThenByDescending(episode => episode.PublishedUtc)
            .Select(episode => Row(shelf, episode) with { Group = shelf.Done.Contains(episode.Id) ? "Played" : "New" })];

    private static IEnumerable<Episode> Subscribed(CarShelf shelf)
    {
        var shows = shelf.Shows.Select(show => show.FeedUrl).ToHashSet(StringComparer.Ordinal);
        return shelf.Episodes.Where(episode => shows.Contains(episode.FeedId) && !string.IsNullOrWhiteSpace(episode.AudioUrl));
    }

    private static CarItem Row(CarShelf shelf, Episode episode) => new(
        CarIds.Of(CarIds.Episode, episode.Id),
        episode.Title,
        episode.Duration is { } length && length > TimeSpan.Zero
            ? $"{shelf.ShowName(episode.FeedId)} · {Quantities.Duration(length)}"
            : shelf.ShowName(episode.FeedId),
        Art: CarArt.Show(episode.FeedId),
        Heard: shelf.Done.Contains(episode.Id) ? 1 : Heard(shelf, episode.Id, episode.Duration));
}
