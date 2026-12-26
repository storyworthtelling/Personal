using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>
/// The owner's files in place of the streams asked for (<see cref="LibraryMerge"/>'s "the local file always wins", for
/// what Discover plays without filing). The title has to agree exactly: a live take asked for is not the studio cut
/// they have. All or none, since one player plays a whole run and it is chosen by the run's first song.
/// </summary>
public static class OwnedCopies
{
    public static IReadOnlyList<Track> Instead(IReadOnlyList<Track> asked, IReadOnlyList<Track> library)
    {
        var files = library.Where(track => track.Availability == TrackAvailability.Local).ToList();
        var mine = asked
            .Select(track => track.Availability == TrackAvailability.Local
                ? track
                : files.FirstOrDefault(file => FilterMatch.Equals(file.Title, track.Title)
                    && TrackIdentity.SameArtist(file.ArtistName, track.ArtistName)))
            .OfType<Track>()
            .ToList();
        return mine.Count == asked.Count ? mine : asked;
    }
}
