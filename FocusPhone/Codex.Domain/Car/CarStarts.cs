using Codex.Domain.Audio;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Domain.Car;

/// <summary>Where a stored queue stands: what is on it, and which was last playing.</summary>
public sealed record CarPlace(IReadOnlyList<string> Queue, int Index);

/// <summary>
/// Something to play: which side, the whole run and where in it. <paramref name="Keeps"/> says the run is a new one, to be
/// stored in place of the old; picking a stored run back up stores nothing. <paramref name="RadioSeed"/> names the song a
/// radio came from.
/// </summary>
public sealed record CarStart(
    CarSide Side, IReadOnlyList<string> Ids, int Index, TimeSpan From, bool Keeps, string? RadioSeed = null);

/// <summary>What was asked for aloud, as the car hands it over: the words, and the parts it made out when it did.</summary>
public sealed record CarAsk(
    string? Words, string? Title = null, string? Artist = null, string? Album = null, string? Playlist = null, string? Genre = null)
{
    public bool IsEmpty => new[] { Words, Title, Artist, Album, Playlist, Genre }.All(string.IsNullOrWhiteSpace);
}

/// <summary>
/// What a tap or a spoken ask in the car plays, by the rules Score's own screens use: a song plays the page it was on from
/// that song, an episode goes ahead of the run already lined up and picks up where it was left, and Resume picks a stored
/// queue up at its place.
/// </summary>
public static class CarStarts
{
    /// <summary>A drive's worth of radio at once: the top-up that keeps a radio going runs only while Score's screen is open.</summary>
    public const int RadioSongs = 75;

    public static CarPlace? Place(CarShelf shelf, CarSide side)
    {
        var queue = shelf.Queue(side);
        return QueueResume.Pick(queue, shelf.Progress) is { } point ? new(queue, point.Index) : null;
    }

    /// <summary>The side played most recently; music when neither has been.</summary>
    public static CarSide LastSide(CarShelf shelf)
    {
        var music = Newest(shelf, CarSide.Music);
        var podcasts = Newest(shelf, CarSide.Podcasts);
        if (music is null && podcasts is null)
        {
            return shelf.Queue(CarSide.Music).Count > 0 || shelf.Queue(CarSide.Podcasts).Count == 0 ? CarSide.Music : CarSide.Podcasts;
        }
        return podcasts is null || music >= podcasts ? CarSide.Music : CarSide.Podcasts;
    }

    /// <summary>The queue last playing, or the one asked for, at its place; null with nothing stored.</summary>
    public static CarStart? Resume(CarShelf shelf, DateTimeOffset now, CarSide? asked = null)
    {
        var side = asked ?? LastSide(shelf);
        return Place(shelf, side) is { } place
            ? new(side, place.Queue, place.Index, From(shelf, side, place.Queue[place.Index], now), Keeps: false)
            : null;
    }

    /// <summary>What a tap on <paramref name="id"/> plays; null when it is no longer there.</summary>
    public static CarStart? For(CarShelf shelf, string id, DateTimeOffset now, Random random)
    {
        var (kind, rest) = CarIds.Read(id);
        switch (kind)
        {
            case CarIds.Resume:
                return Resume(shelf, now, rest == nameof(CarSide.Podcasts) ? CarSide.Podcasts : CarSide.Music);
            case CarIds.UpNext:
                var side = LastSide(shelf);
                var queue = shelf.Queue(side);
                var at = queue.ToList().IndexOf(rest);
                return at < 0 ? null : new(side, queue, at, From(shelf, side, rest, now, songFromStart: true), Keeps: false);
            case CarIds.Episode:
                return Episode(shelf, rest, now);
            case CarIds.Song:
                var (song, page) = CarIds.Split(rest);
                return Song(shelf, song, page);
            case CarIds.Shuffle:
                return Shuffled(CarBrowse.Tracks(shelf, rest), random);
            case CarIds.ShuffleAll:
                return Shuffled(shelf.Songs, random);
            case CarIds.Show:
                return Show(shelf, rest, now);
            case CarIds.Artist:
                return Shuffled(CarBrowse.Tracks(shelf, id), random);
            default:
                return InOrder(CarBrowse.Tracks(shelf, id), 0);
        }
    }

    /// <summary>A radio from a song, long enough for a drive.</summary>
    public static CarStart? Radio(CarShelf shelf, string? songId, TasteProfile taste, Random random)
    {
        if (songId is null || shelf.Song(songId) is not { } seed)
        {
            return null;
        }

        var run = SongRadio.Start(seed, shelf.Catalog, taste, random).ToList();
        while (run.Count < RadioSongs && SongRadio.More(seed, run, shelf.Catalog, taste, random) is { Count: > 0 } more)
        {
            run.AddRange(more);
        }
        return InOrder(run, 0) is { } start ? start with { RadioSeed = seed.Id } : null;
    }

    /// <summary>
    /// What to play for a spoken ask: nothing said picks up where playing stopped. A playlist or show by its exact name
    /// comes first, then an artist, an album, a song and a genre; failing those, whichever holds the words.
    /// </summary>
    public static CarStart? Asked(CarShelf shelf, CarAsk ask, DateTimeOffset now, Random random)
    {
        if (ask.IsEmpty)
        {
            return Resume(shelf, now);
        }

        if (Name(ask.Playlist) is { } list && Find(shelf, list, now, random, exact: false) is { } named)
        {
            return named;
        }
        if (Name(ask.Title) is { } title)
        {
            var song = shelf.Songs.Where(track => FilterMatch.Equals(track.DisplayTitle, title)
                    && (Name(ask.Artist) is not { } by || FilterMatch.Matches(track.DisplayArtist, by)))
                .FirstOrDefault();
            if (song is not null)
            {
                return Song(shelf, song.Id, string.Empty);
            }
        }
        if (Name(ask.Album) is { } album && shelf.Catalog.Albums().FirstOrDefault(held => FilterMatch.Matches(held.Name, album)
                && (Name(ask.Artist) is not { } by || FilterMatch.Matches(held.AlbumArtist, by))) is { } record)
        {
            return InOrder(CarShelf.Playable(record.Tracks), 0);
        }

        foreach (var words in new[] { Name(ask.Words), Name(ask.Artist), Name(ask.Genre) }.OfType<string>())
        {
            if ((Find(shelf, words, now, random, exact: true) ?? Find(shelf, words, now, random, exact: false)) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static CarStart? Find(CarShelf shelf, string words, DateTimeOffset now, Random random, bool exact)
    {
        bool Is(string? name) => exact ? FilterMatch.Equals(name, words) : FilterMatch.Matches(name, words);

        if (shelf.Playlists.FirstOrDefault(list => Is(list.Name)) is { } playlist
            && InOrder(CarBrowse.Tracks(shelf, CarIds.Of(CarIds.Playlist, playlist.Id)), 0) is { } listed)
        {
            return listed;
        }
        if (shelf.Shows.FirstOrDefault(show => Is(show.Title)) is { } subscribed && Show(shelf, subscribed.FeedUrl, now) is { } newest)
        {
            return newest;
        }
        if (shelf.Catalog.Artists().FirstOrDefault(artist => Is(artist.Name)) is { } who
            && Shuffled(CarShelf.Playable(who.Tracks), random) is { } theirs)
        {
            return theirs;
        }
        if (shelf.Catalog.Albums().FirstOrDefault(album => Is(album.Name)) is { } record
            && InOrder(CarShelf.Playable(record.Tracks), 0) is { } whole)
        {
            return whole;
        }
        if (shelf.Songs.FirstOrDefault(track => Is(track.DisplayTitle)) is { } song)
        {
            return Song(shelf, song.Id, string.Empty);
        }
        return shelf.Catalog.Genres().FirstOrDefault(Is) is { } genre
            ? Shuffled(CarShelf.Playable(shelf.Catalog.TracksInGenre(genre)), random)
            : null;
    }

    // The page the song was tapped on, from that song; with no page, its album.
    private static CarStart? Song(CarShelf shelf, string id, string page)
    {
        if (shelf.Song(id) is not { } track)
        {
            return null;
        }

        var run = CarBrowse.Tracks(shelf, page);
        var at = run.ToList().FindIndex(other => other.Id == id);
        if (at < 0)
        {
            run = CarShelf.Playable(shelf.Catalog.TracksInAlbum(track.DisplayAlbumArtist, track.DisplayAlbum));
            at = run.ToList().FindIndex(other => other.Id == id);
        }
        return InOrder(run, at);
    }

    // Ahead of the run already lined up, which plays on after it.
    private static CarStart? Episode(CarShelf shelf, string id, DateTimeOffset now) => shelf.Episode(id) is null ? null
        : new(CarSide.Podcasts, [id, .. shelf.Queue(CarSide.Podcasts).Where(other => other != id && !shelf.Done.Contains(other))], 0,
            From(shelf, CarSide.Podcasts, id, now), Keeps: true);

    // A show by name plays its newest unplayed episode, then the others, newest first.
    private static CarStart? Show(CarShelf shelf, string feedId, DateTimeOffset now)
    {
        var all = shelf.Episodes.Where(episode => episode.FeedId == feedId && shelf.Episode(episode.Id) is not null)
            .OrderByDescending(episode => episode.PublishedUtc).ToList();
        var fresh = all.Where(episode => !shelf.Done.Contains(episode.Id)).ToList();
        var run = (fresh.Count > 0 ? fresh : all.Take(1)).Select(episode => episode.Id).ToList();
        return run.Count == 0 ? null : new(CarSide.Podcasts, run, 0, From(shelf, CarSide.Podcasts, run[0], now), Keeps: true);
    }

    private static CarStart? Shuffled(IReadOnlyList<Track> tracks, Random random) =>
        InOrder(new ShufflePlanner(random).Shuffle(tracks), 0);

    private static CarStart? InOrder(IReadOnlyList<Track> tracks, int index) => tracks.Count == 0 ? null
        : new(CarSide.Music, [.. tracks.Select(track => track.Id)], Math.Max(0, index), TimeSpan.Zero, Keeps: true);

    private static TimeSpan From(CarShelf shelf, CarSide side, string id, DateTimeOffset now, bool songFromStart = false)
    {
        var book = new PlaybackProgressBook(shelf.Progress);
        return side == CarSide.Podcasts ? book.ResumeWithRewind(id, now) ?? TimeSpan.Zero
            : songFromStart ? TimeSpan.Zero
            : book.Resume(id) ?? TimeSpan.Zero;
    }

    private static DateTimeOffset? Newest(CarShelf shelf, CarSide side)
    {
        var queue = shelf.Queue(side).ToHashSet(StringComparer.Ordinal);
        return shelf.Progress.Where(entry => queue.Contains(entry.MediaId)).Select(entry => (DateTimeOffset?)entry.UpdatedUtc).Max();
    }

    private static string? Name(string? said) => string.IsNullOrWhiteSpace(said) ? null : said.Trim();
}
