using Watch.Domain.Kit;

namespace Watch.Domain.Wave;

/// <summary>
/// Search by voice (P14 C4, W-6.1.6, A19): the words the system's dictation heard, matched on the wrist against the library it
/// holds; nothing is sent anywhere to be matched. A find is anything every word said begins a word of (<see cref="SearchWords"/>):
/// an artist by name, an album by its name and artist, a playlist by name, a song by its title and artist, a show by its title
/// and an episode by its title and show. Finds come in that order, each kind as browse lists it, at most <see cref="Most"/>.
/// </summary>
public static class WaveSearch
{
    /// <summary>The most finds shown: a short list on the wrist, which a longer search narrows.</summary>
    public const int Most = 40;

    public static IReadOnlyList<BrowseRow> Find(LibraryShelves shelves, string? query)
    {
        var asked = SearchWords.Of(query);
        if (asked.Count == 0)
        {
            return [];
        }

        bool Said(params string[] names) => SearchWords.Match(asked, names.SelectMany(SearchWords.Of).ToList());

        var tracks = shelves.Tracks;
        var artists = WaveBrowse.Artists(tracks).Where(row => row.Label != WaveWords.UnknownArtist && Said(row.Label));
        var albums = WaveBrowse.Albums(tracks).Where(row => row.Label != WaveWords.UnknownAlbum && Said(row.Label, row.Detail ?? string.Empty));
        var playlists = shelves.Playlists.Where(list => Said(list.Name)).Select(list => WaveBrowse.PlaylistRow(shelves, list));
        var songs = tracks.Where(track => Said(track.Title, WaveBrowse.ArtistOf(track)))
            .OrderBy(track => WaveBrowse.Key(WaveBrowse.Title(track)), StringComparer.Ordinal)
            .Select(track => WaveBrowse.TrackRow(track, WaveBrowse.ArtistOf));
        var shows = WaveBrowse.Shows(shelves.Episodes).Where(row => Said(row.Label));
        var episodes = shelves.Episodes.Where(episode => Said(episode.Title, episode.ShowTitle))
            .OrderByDescending(episode => episode.Published)
            .Select(episode => WaveBrowse.EpisodeRow(episode, withShow: true));

        return artists.Concat(albums).Concat(playlists).Concat(songs).Concat(shows).Concat(episodes).Take(Most).ToList();
    }
}
