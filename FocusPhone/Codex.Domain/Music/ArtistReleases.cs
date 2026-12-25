using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>A record an artist released, as a catalogue lists it.</summary>
public sealed record ArtistRelease(string Artist, string Title, DateOnly Released);

/// <summary>
/// New from your artists (the Score card's approved board 2): which artists in the library are asked about, and which
/// of what they released becomes a pick. Only artists the owner has at least <see cref="MinimumSongs"/> songs by are
/// asked about, most songs first and at most <see cref="MaxArtists"/>; a release is new when it came out within the
/// last <see cref="WeekDays"/> days. Nothing the owner holds, and nothing a recent pile offered, comes back as new.
/// </summary>
public static class ArtistReleases
{
    public const int MinimumSongs = 2;

    /// <summary>The most artists asked about on one Friday, so the run stays a few minutes.</summary>
    public const int MaxArtists = 150;

    public const int WeekDays = 7;

    /// <summary>The library's artists worth asking about, most songs first, each spelled as most of its songs spell it.</summary>
    public static IReadOnlyList<string> Artists(IReadOnlyList<Track> catalog) =>
    [
        .. catalog
            .Where(track => !string.IsNullOrWhiteSpace(track.ArtistName))
            .GroupBy(track => Fold(track.ArtistName))
            .Where(group => group.Count() >= MinimumSongs)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Take(MaxArtists)
            .Select(group => group
                .GroupBy(track => track.ArtistName.Trim())
                .OrderByDescending(spelling => spelling.Count())
                .First().Key),
    ];

    /// <summary>What the artists released that week and the owner hasn't got or been offered, newest first.</summary>
    public static IReadOnlyList<Recommendation> Picks(
        IEnumerable<ArtistRelease> found, IReadOnlyList<Track> catalog, CrateHistory history, DateOnly today)
    {
        var oldest = today.AddDays(-WeekDays);
        var recent = found
            .Where(release => release.Released <= today && release.Released >= oldest)
            .OrderByDescending(release => release.Released)
            .Select(release => new Recommendation(
                release.Title.Trim(), release.Artist.Trim(), Why(release.Artist, catalog), DiscoveryKind.Album,
                FromYourArtist: true));

        return history.Fresh(Discoveries.Unowned(recent, catalog));
    }

    /// <summary>"You have 2 of their albums." What the owner already has of this artist, as the pick's reason.</summary>
    public static string Why(string artist, IReadOnlyList<Track> catalog)
    {
        var albums = catalog
            .Where(track => TrackIdentity.SameArtist(track.ArtistName, artist) && !string.IsNullOrWhiteSpace(track.AlbumName))
            .Select(track => track.AlbumName.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return albums.Count switch
        {
            0 => $"You have {Quantities.Number(catalog.Count(track => TrackIdentity.SameArtist(track.ArtistName, artist)))} of their songs.",
            1 => $"You have their album {albums[0]}.",
            _ => $"You have {Quantities.Number(albums.Count)} of their albums.",
        };
    }

    private static string Fold(string value) => Design.FilterMatch.Fold(value.Trim());
}
