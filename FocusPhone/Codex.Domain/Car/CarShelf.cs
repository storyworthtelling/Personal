using Codex.Domain.Audio;
using Codex.Domain.Music;

namespace Codex.Domain.Car;

/// <summary>Which of Score's two stored queues: the run of songs or the run of episodes.</summary>
public enum CarSide
{
    Music,
    Podcasts,
}

/// <summary>
/// What Score holds when the car asks (Android Auto, the owner's approved boards, Jan 2027): the library its own screens
/// show, the playlists, the subscribed shows with their cached episodes and which are done, the two stored queues and where
/// everything was left. The head reads the stores; everything the car shows or starts is worked out from this.
/// </summary>
public sealed record CarShelf(
    MusicCatalog Catalog,
    IReadOnlyList<Playlist> Playlists,
    IReadOnlyList<PodcastSubscription> Shows,
    IReadOnlyList<Episode> Episodes,
    IReadOnlySet<string> Done,
    IReadOnlyList<string> MusicQueue,
    IReadOnlyList<string> PodcastQueue,
    IReadOnlyCollection<PlaybackProgress> Progress)
{
    private IReadOnlyList<Track>? songs;
    private Dictionary<string, Track>? songById;
    private Dictionary<string, Episode>? episodeById;

    /// <summary>Every song that can play, by title.</summary>
    public IReadOnlyList<Track> Songs => songs ??= Playable(Catalog.Songs());

    public Track? Song(string id) =>
        (songById ??= Songs.GroupBy(track => track.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal)).GetValueOrDefault(id);

    public Episode? Episode(string id) =>
        (episodeById ??= Episodes.Where(episode => !string.IsNullOrWhiteSpace(episode.AudioUrl))
            .GroupBy(episode => episode.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal)).GetValueOrDefault(id);

    public string ShowName(string feedId) =>
        Shows.FirstOrDefault(show => show.FeedUrl == feedId)?.Title ?? "Podcast";

    /// <summary>A stored queue, cut to what can still play.</summary>
    public IReadOnlyList<string> Queue(CarSide side) => side == CarSide.Music
        ? [.. MusicQueue.Where(id => Song(id) is not null)]
        : [.. PodcastQueue.Where(id => Episode(id) is not null)];

    public static IReadOnlyList<Track> Playable(IEnumerable<Track> tracks) => [.. tracks.Where(track => track.IsPlayable)];
}
