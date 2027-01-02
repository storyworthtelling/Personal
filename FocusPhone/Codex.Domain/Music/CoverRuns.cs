using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>Songs grouped so that one cover is asked for once: an album's together, a song with no album alone.</summary>
public static class CoverRuns
{
    public static IReadOnlyList<IReadOnlyList<Track>> Of(IEnumerable<Track> tracks) =>
        [.. tracks
            .GroupBy(track => string.IsNullOrWhiteSpace(track.AlbumName)
                ? (track.Id, string.Empty)
                : (FilterMatch.Fold(track.DisplayAlbumArtist), FilterMatch.Fold(track.AlbumName)))
            .Select(group => (IReadOnlyList<Track>)[.. group])];
}
