namespace Codex.Domain.Music;

/// <summary>
/// A radio from a song (the Score card's approved board 4, Dec 2026): the song, then songs from the owner's own library
/// like it, by artist, genre and tempo and by the taste profile, never the same artist twice in a row, about
/// <see cref="Batch"/> at a time, with more added as it runs out (<see cref="NeedsMore"/>). It is an ordinary queue, so
/// it is skipped, edited and carried to the watch like any other. A song with nothing in common with the seed, one the
/// taste profile avoids, or one that can't be played is never on it, so a narrow library gives a shorter radio rather
/// than a padded one.
/// </summary>
public static class SongRadio
{
    /// <summary>How many songs a radio adds at a time.</summary>
    public const int Batch = 25;

    /// <summary>More is added once fewer than this many are left after the one playing.</summary>
    public const int TopUpWhenLeft = 5;

    /// <summary>The most songs one artist has in a batch, so the seed's own artist doesn't take every other slot.</summary>
    public const int MostByOneArtist = 6;

    private const double SameArtist = 3;
    private const double SameAlbumArtist = 2;
    private const double SameGenre = 2;
    private const double CloseTempo = 1.5;
    private const double NearTempo = 0.75;
    private const double CloseTempoRatio = 0.06;
    private const double NearTempoRatio = 0.12;
    private const double ArtistTheOwnerPlays = 1;
    private const double GenreTheOwnerPlays = 0.5;

    private static readonly StringComparer Name = StringComparer.OrdinalIgnoreCase;

    /// <summary>A new radio: the seed, then the first batch.</summary>
    public static IReadOnlyList<Track> Start(Track seed, MusicCatalog catalog, TasteProfile taste, Random random) =>
        [seed, .. Pick(seed, [seed.Id], seed.DisplayArtist, catalog, taste, random)];

    /// <summary>The next batch for a radio that already holds <paramref name="sofar"/>, in order: none of them again,
    /// and not the last one's artist first.</summary>
    public static IReadOnlyList<Track> More(
        Track seed, IReadOnlyList<Track> sofar, MusicCatalog catalog, TasteProfile taste, Random random) =>
        Pick(seed, [.. sofar.Select(track => track.Id)], sofar.Count > 0 ? sofar[^1].DisplayArtist : seed.DisplayArtist,
            catalog, taste, random);

    /// <summary>Whether the radio, playing <paramref name="index"/> of <paramref name="count"/>, should be given more.</summary>
    public static bool NeedsMore(int index, int count) => index >= 0 && count - index - 1 < TopUpWhenLeft;

    private static IReadOnlyList<Track> Pick(
        Track seed, IReadOnlyCollection<string> already, string lastArtist, MusicCatalog catalog, TasteProfile taste,
        Random random)
    {
        var held = already.ToHashSet(StringComparer.Ordinal);
        var ranked = catalog.Songs()
            .Where(track => track.IsPlayable && !held.Contains(track.Id) && !Avoided(track, taste))
            .Select(track => (Track: track, Score: Likeness(seed, track, taste)))
            .Where(scored => scored.Score > 0)
            .GroupBy(scored => scored.Score)
            .OrderByDescending(tier => tier.Key)
            .SelectMany(tier => tier.Select(scored => scored.Track).OrderBy(_ => random.Next()))
            .ToList();

        var picked = new List<Track>();
        var byArtist = new Dictionary<string, int>(Name);
        var previous = lastArtist;
        while (picked.Count < Batch)
        {
            var at = ranked.FindIndex(track =>
                !Name.Equals(track.DisplayArtist, previous)
                && byArtist.GetValueOrDefault(track.DisplayArtist) < MostByOneArtist);
            if (at < 0)
            {
                break;
            }

            var next = ranked[at];
            ranked.RemoveAt(at);
            picked.Add(next);
            byArtist[next.DisplayArtist] = byArtist.GetValueOrDefault(next.DisplayArtist) + 1;
            previous = next.DisplayArtist;
        }

        return picked;
    }

    private static double Likeness(Track seed, Track other, TasteProfile taste)
    {
        var score = 0.0;
        if (Name.Equals(seed.DisplayArtist, other.DisplayArtist))
        {
            score += SameArtist;
        }
        else if (Name.Equals(seed.DisplayAlbumArtist, other.DisplayAlbumArtist))
        {
            score += SameAlbumArtist;
        }

        if (Name.Equals(seed.DisplayGenre, other.DisplayGenre))
        {
            score += SameGenre;
        }

        if (seed.Bpm > 0 && other.Bpm > 0)
        {
            var apart = Math.Abs(other.Bpm - seed.Bpm) / (double)seed.Bpm;
            score += apart <= CloseTempoRatio ? CloseTempo : apart <= NearTempoRatio ? NearTempo : 0;
        }

        if (score > 0 || taste.TopArtists.Contains(other.DisplayArtist, Name))
        {
            score += taste.TopArtists.Contains(other.DisplayArtist, Name) ? ArtistTheOwnerPlays : 0;
            score += taste.TopGenres.Contains(other.DisplayGenre, Name) ? GenreTheOwnerPlays : 0;
        }

        return score;
    }

    private static bool Avoided(Track track, TasteProfile taste) =>
        taste.Avoids.Contains(track.DisplayArtist, Name) || taste.Avoids.Contains(track.DisplayGenre, Name);
}

/// <summary>The radio's words on Playing (board 4).</summary>
public static class RadioWords
{
    /// <summary>"Radio from Harbour Light", the header's quiet line.</summary>
    public static string Header(string seedTitle) => "Radio from " + seedTitle.Trim();
}
