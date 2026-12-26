using Codex.Domain.Audio;
using Codex.Domain.Music;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// What Score holds when the wrist asks for its library (P14 C2): the owned tracks as the catalogue cache read them, the
/// streamed tracks the owner saved, the playlists, the subscribed shows, their cached episodes, and which episodes are done.
/// The head reads the stores; this is the snapshot the pure half works from.
/// </summary>
public sealed record ScoreShelf(
    IReadOnlyList<Track> Owned,
    IReadOnlyList<Track> Saved,
    IReadOnlyList<Playlist> Playlists,
    IReadOnlyList<PodcastSubscription> Shows,
    IReadOnlyList<Episode> Episodes,
    IReadOnlyCollection<string> Played);

/// <summary>
/// Score's library as the wrist sees it (P14 C2, A17, A19, A73): the one merged library Score's screens show
/// (<see cref="LibraryMerge"/>, owned files winning), in the catalogue's own order, a page at a time with an edition per
/// part, and every item by its digest (<see cref="WaveIds"/>). A streamed track differs from an owned one only by
/// <see cref="WaveTrack.Phone"/>; a track the provider stopped carrying, and an episode with no audio, are left out, since
/// the wrist could not play them. Names are one line and cut to the wire's limits. It is also the index the rest of
/// Score's half reads: a digest back to Score's own track or episode, and a media id to its digest.
/// </summary>
public sealed class WaveLibrary
{
    private readonly List<Track> tracks;
    private readonly List<WaveTrack> wireTracks;
    private readonly List<WavePlaylist> wirePlaylists;
    private readonly List<WaveEpisode> wireEpisodes;
    private readonly Dictionary<string, Track> trackById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Episode> episodeById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> trackIdByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> episodeIdByKey = new(StringComparer.Ordinal);
    private readonly string trackEdition;
    private readonly string playlistEdition;
    private readonly string episodeEdition;

    public WaveLibrary(ScoreShelf shelf)
    {
        // The library Score's screens show: owned files first, streams the merge kept, in the catalogue's order; each id once.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        tracks = new MusicCatalog(LibraryMerge.Merge(shelf.Owned, shelf.Saved)).Songs()
            .Where(track => track.IsPlayable && seen.Add(track.Id))
            .Take(WaveLimits.TracksPerPage * WaveLimits.LibraryPages)
            .ToList();
        wireTracks = tracks.Select(Wire).ToList();
        foreach (var track in tracks)
        {
            var id = WaveIds.Track(track.Id);
            trackById[id] = track;
            trackIdByKey[track.Id] = id;
        }

        var lists = new HashSet<string>(StringComparer.Ordinal);
        wirePlaylists = shelf.Playlists
            .Select(playlist => Wire(playlist, tracks))
            .Where(playlist => playlist.Name.Length > 0 && lists.Add(playlist.Id))
            .Take(WaveLimits.PlaylistsPerPage * WaveLimits.LibraryPages)
            .ToList();

        var shows = shelf.Shows.GroupBy(show => show.FeedUrl, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.First().Title, StringComparer.Ordinal);
        var played = shelf.Played.ToHashSet(StringComparer.Ordinal);
        var episodes = new HashSet<string>(StringComparer.Ordinal);
        var offered = shelf.Episodes
            .Where(episode => shows.ContainsKey(episode.FeedId) && !string.IsNullOrWhiteSpace(episode.AudioUrl) && episodes.Add(episode.Id))
            .OrderByDescending(episode => episode.PublishedUtc)
            .ThenBy(episode => episode.Id, StringComparer.Ordinal)
            .Take(WaveLimits.EpisodesPerPage * WaveLimits.LibraryPages)
            .ToList();
        wireEpisodes = offered.Select(episode => Wire(episode, shows[episode.FeedId], played.Contains(episode.Id))).ToList();
        foreach (var episode in offered)
        {
            var id = WaveIds.Episode(episode.Id);
            episodeById[id] = episode;
            episodeIdByKey[episode.Id] = id;
        }

        trackEdition = Edition(wireTracks.Select(track => string.Join('\t',
            track.Id, track.Title, track.Artist, track.Album, track.AlbumArtist, track.Genre, track.Number, track.Disc, (long)track.Length.TotalMilliseconds, track.Bpm, track.Phone)));
        playlistEdition = Edition(wirePlaylists.Select(playlist => string.Join('\t', [playlist.Id, playlist.Name, .. playlist.Tracks])));
        episodeEdition = Edition(wireEpisodes.Select(episode => string.Join('\t',
            episode.Id, episode.Show, episode.ShowTitle, episode.Title, episode.Published.ToUnixTimeMilliseconds(), (long)episode.Length.TotalMilliseconds, episode.Played)));
    }

    /// <summary>The merged tracks the wrist is offered, in the catalogue's order.</summary>
    public IReadOnlyList<Track> Tracks => tracks;

    /// <summary>The page the wrist asked for, or null past the last.</summary>
    public WaveMessage? Page(LibraryAsk ask)
    {
        if (ask.Page < 0 || ask.Page >= Pages(ask.Part))
        {
            return null;
        }
        var pages = Pages(ask.Part);
        return ask.Part switch
        {
            LibraryPart.Tracks => new LibraryTracks(ask.Page, pages, trackEdition, Slice(wireTracks, ask.Page, WaveLimits.TracksPerPage)),
            LibraryPart.Playlists => new LibraryPlaylists(ask.Page, pages, playlistEdition, Slice(wirePlaylists, ask.Page, WaveLimits.PlaylistsPerPage)),
            _ => new LibraryEpisodes(ask.Page, pages, episodeEdition, Slice(wireEpisodes, ask.Page, WaveLimits.EpisodesPerPage)),
        };
    }

    /// <summary>How many pages a part takes: at least one, which is empty for an empty part.</summary>
    public int Pages(LibraryPart part) => part switch
    {
        LibraryPart.Tracks => PagesOf(wireTracks.Count, WaveLimits.TracksPerPage),
        LibraryPart.Playlists => PagesOf(wirePlaylists.Count, WaveLimits.PlaylistsPerPage),
        _ => PagesOf(wireEpisodes.Count, WaveLimits.EpisodesPerPage),
    };

    /// <summary>Score's track behind a digest, or null.</summary>
    public Track? Track(string id) => trackById.GetValueOrDefault(id);

    /// <summary>Score's episode behind a digest, or null.</summary>
    public Episode? Episode(string id) => episodeById.GetValueOrDefault(id);

    /// <summary>The medium and digest of a media id Score plays, or null for one the library does not offer the wrist.</summary>
    public (WaveMedium Medium, string Id)? Item(string? mediaId)
    {
        if (mediaId is null)
        {
            return null;
        }
        if (trackIdByKey.TryGetValue(mediaId, out var track))
        {
            return (WaveMedium.Music, track);
        }
        return episodeIdByKey.TryGetValue(mediaId, out var episode) ? (WaveMedium.Podcast, episode) : null;
    }

    /// <summary>The media id behind a digest of <paramref name="medium"/>, or null.</summary>
    public string? MediaId(WaveMedium medium, string id) =>
        medium == WaveMedium.Music ? Track(id)?.Id : Episode(id)?.Id;

    /// <summary>Whether a track plays only through the phone (A62): a streamed one.</summary>
    public bool PlaysOnPhoneOnly(string id) => Track(id)?.Availability == TrackAvailability.Streaming;

    /// <summary>The length of a track or an episode by its digest, when known.</summary>
    public TimeSpan? Length(string id) =>
        Track(id) is { } track ? Span(track.Duration)
        : Episode(id) is { Duration: { } duration } ? Span(duration)
        : null;

    private static WaveTrack Wire(Track track) => new(
        WaveIds.Track(track.Id),
        WaveText.Line(track.Title, WaveLimits.Title),
        WaveText.Line(track.ArtistName, WaveLimits.Name),
        WaveText.Line(track.AlbumName, WaveLimits.Name),
        WaveText.Line(track.AlbumArtist, WaveLimits.Name),
        WaveText.Line(track.Genre, WaveLimits.Genre),
        Within(track.TrackNumber, WaveLimits.Number),
        Within(track.DiscNumber, WaveLimits.Disc),
        Span(track.Duration),
        Within(track.Bpm, WaveLimits.Bpm),
        track.Availability == TrackAvailability.Streaming);

    // A playlist's tracks are the library's, read as Score's own screens read them (a rules list from the catalogue).
    private static WavePlaylist Wire(Playlist playlist, IReadOnlyList<Track> library)
    {
        var listed = new HashSet<string>(StringComparer.Ordinal);
        var ids = playlist.Tracks(library)
            .Select(track => WaveIds.Track(track.Id))
            .Where(listed.Add)
            .Take(WaveLimits.PlaylistTracks)
            .ToList();
        return new WavePlaylist(WaveIds.Playlist(playlist.Id), WaveText.Line(playlist.Name, WaveLimits.Name), ids);
    }

    private static WaveEpisode Wire(Episode episode, string showTitle, bool played) => new(
        WaveIds.Episode(episode.Id),
        WaveIds.Show(episode.FeedId),
        WaveText.Line(showTitle, WaveLimits.Name),
        WaveText.Line(episode.Title, WaveLimits.Title),
        episode.PublishedUtc < DateTimeOffset.UnixEpoch ? DateTimeOffset.UnixEpoch : episode.PublishedUtc,
        Span(episode.Duration ?? TimeSpan.Zero),
        played);

    // A number the wire can carry, or 0 (unknown) for one it cannot.
    private static int Within(int value, int most) => value >= 0 && value <= most ? value : 0;

    // Whole milliseconds, from nothing to the longest the wire carries.
    private static TimeSpan Span(TimeSpan span) =>
        span <= TimeSpan.Zero ? TimeSpan.Zero
        : span >= WaveLimits.Length ? WaveLimits.Length
        : TimeSpan.FromMilliseconds(Math.Floor(span.TotalMilliseconds));

    private static int PagesOf(int count, int perPage) => Math.Max(1, (count + perPage - 1) / perPage);

    private static List<T> Slice<T>(List<T> items, int page, int perPage) => items.Skip(page * perPage).Take(perPage).ToList();

    private static string Edition(IEnumerable<string> lines) => WaveIds.Edition(string.Join('\n', lines));
}
