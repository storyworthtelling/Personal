using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>What asking a service about one song came to. "It doesn't carry it" and "nobody could ask" are different:
/// only the first may strike a saved song off.</summary>
public sealed record StreamLookup(bool Answered, Track? Track)
{
    public static readonly StreamLookup NotCarried = new(true, null);
    public static readonly StreamLookup Unanswered = new(false, null);
}

/// <summary>
/// A streaming service's catalogue, as Score asks it: by words, by song, by the album a song is on. Ids handed in and out
/// are Score's own (the service's prefix and its id). A search or an album that can't be had comes back empty, never as
/// an exception.
/// </summary>
public interface IStreamingCatalog
{
    Task<IReadOnlyList<Track>> SearchAsync(string query, CancellationToken cancellationToken);

    Task<StreamLookup> LookUpAsync(string trackId, CancellationToken cancellationToken);

    /// <summary>
    /// Asks about many songs, as few requests as the service allows; an id left out of the answer was not answered. One at a
    /// time, thousands of saved songs would be thousands of requests a day.
    /// </summary>
    async Task<IReadOnlyDictionary<string, StreamLookup>> LookUpManyAsync(IReadOnlyList<string> trackIds, CancellationToken cancellationToken)
    {
        var answers = new Dictionary<string, StreamLookup>(StringComparer.Ordinal);
        foreach (var id in trackIds)
        {
            if (await LookUpAsync(id, cancellationToken) is { Answered: true } answer)
            {
                answers[id] = answer;
            }
        }

        return answers;
    }

    /// <summary>The address of a song's cover, or null with none.</summary>
    Task<string?> ArtworkUrlAsync(string trackId, CancellationToken cancellationToken);

    /// <summary>The address of the cover of a song whose names are already known, for a service that can find it by those.</summary>
    Task<string?> CoverUrlAsync(Track track, CancellationToken cancellationToken) => ArtworkUrlAsync(track.Id, cancellationToken);

    /// <summary>Every song on the album the given one belongs to, in the album's order.</summary>
    Task<IReadOnlyList<Track>> AlbumTracksAsync(string trackId, CancellationToken cancellationToken);

    /// <summary>The service's own pictures of artists.</summary>
    IArtistPictureSource ArtistPictures { get; }
}

/// <summary>Where a streaming service keeps an artist's picture: one word on how each look went, for the log.</summary>
public interface IArtistPictureSource
{
    /// <summary>The service's word in the photo's log line.</summary>
    string Word { get; }

    ArtistPhotoSource Source { get; }

    Task<(Uri? Picture, string Outcome)> FindAsync(string artist, CancellationToken cancellationToken);
}
