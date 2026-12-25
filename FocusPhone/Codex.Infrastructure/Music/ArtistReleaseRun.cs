using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>What a Friday's look at the owner's artists found, and its one log line (counts only, never a name).</summary>
public sealed record ArtistReleaseRunResult(IReadOnlyList<Recommendation> Picks, string Line);

/// <summary>
/// Friday's look at what the owner's artists released that week (the Score card's board 2): every artist
/// <see cref="ArtistReleases.Artists"/> names is asked once, a few at a time, and what they released becomes the
/// week's new picks through <see cref="ArtistReleases.Picks"/>.
/// </summary>
public static class ArtistReleaseRun
{
    /// <summary>How many artists are asked at once, gentle on a keyless catalogue.</summary>
    public const int AtOnce = 4;

    public static async Task<ArtistReleaseRunResult> FindAsync(
        ArtistReleaseFinder finder, IReadOnlyList<Track> catalog, CrateHistory history, DateOnly today,
        CancellationToken cancellationToken)
    {
        var artists = ArtistReleases.Artists(catalog);
        var found = new List<ArtistReleasesFound>();
        foreach (var batch in artists.Chunk(AtOnce))
        {
            found.AddRange(await Task.WhenAll(batch.Select(artist => finder.FindAsync(artist, cancellationToken))));
        }

        var picks = ArtistReleases.Picks(found.SelectMany(each => each.Releases), catalog, history, today);
        var noMatch = found.Count(each => each.Answered && each.Outcome == "no match");
        var failed = found.Count(each => !each.Answered);
        return new(picks, $"NEW RELEASES {artists.Count} artists asked: {picks.Count} new, {noMatch} no match, {failed} failed");
    }
}
