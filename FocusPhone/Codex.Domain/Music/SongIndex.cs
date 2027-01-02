using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>
/// Songs found by <see cref="TrackIdentity.SameSong"/> without asking about every one. The rule needs the titles to agree,
/// whole or with their edition dropped, so only songs filed under the same title are compared. Against thousands of songs
/// on each side, asking about every pair was millions of comparisons each time the library was put together.
/// </summary>
public sealed class SongIndex
{
    private readonly Dictionary<string, List<Track>> whole = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<Track>> plain = new(StringComparer.Ordinal);

    public SongIndex(IEnumerable<Track> tracks)
    {
        foreach (var track in tracks)
        {
            Add(track);
        }
    }

    public void Add(Track track)
    {
        File(whole, FilterMatch.Fold(track.Title), track);
        File(plain, FilterMatch.Fold(TrackIdentity.Simplify(track.Title)), track);
    }

    public bool Holds(Track song) => SameSongs(song).Any();

    /// <summary>Every song here that is the same song, in the order they were added.</summary>
    public IEnumerable<Track> SameSongs(Track song)
    {
        // A song with the same whole title has the same plain one, unless dropping the edition leaves nothing.
        var key = FilterMatch.Fold(TrackIdentity.Simplify(song.Title));
        var under = key.Length > 0 ? plain.GetValueOrDefault(key) : whole.GetValueOrDefault(FilterMatch.Fold(song.Title));
        return under?.Where(held => TrackIdentity.SameSong(held.Title, held.ArtistName, song.Title, song.ArtistName)) ?? [];
    }

    private static void File(Dictionary<string, List<Track>> shelf, string key, Track track)
    {
        if (key.Length == 0)
        {
            return;
        }

        if (!shelf.TryGetValue(key, out var held))
        {
            shelf[key] = held = [];
        }

        held.Add(track);
    }
}
