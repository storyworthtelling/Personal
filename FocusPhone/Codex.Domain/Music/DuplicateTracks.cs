using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>
/// Finds owned tracks that are duplicates of a better copy of the same song — same
/// artist, album, and title — so the library shows one entry per song rather than one
/// per file. Aimed at the Drive-side problem the repo has already run into once:
/// repeated downloads landing as <c>(1)</c>/<c>(2)</c>-suffixed duplicate files.
/// </summary>
public static class DuplicateTracks
{
    /// <summary>
    /// Titles are compared without the loose edition-stripping
    /// <see cref="TrackIdentity"/> uses for cross-service reconciliation, which would
    /// wrongly conflate a live recording or an acoustic take with the studio cut it
    /// merely shares a title with. A real duplicate is the same recording twice
    /// (see <see cref="FindLosers"/>).
    ///
    /// Within a group, the survivor is the highest <see cref="Track.Bitrate"/> — the
    /// signal the owner asked to prefer. A tie (including two files TagLib could not
    /// measure) falls back to the longer <see cref="Track.Duration"/>, since a
    /// truncated rip is the likelier of two otherwise-identical copies to be the worse
    /// one; a further tie falls back to the lower Id, so the result is deterministic
    /// regardless of input order or which file Drive happened to list first — the
    /// same two duplicates must not appear to swap places on every rescan.
    /// </summary>
    public static IReadOnlyList<string> FindLosingIds(IReadOnlyList<Track> tracks) =>
        [.. FindLosers(tracks).Select(loser => loser.LosingId)];

    /// <summary>
    /// Each losing copy with the copy it lost to. The scan sets a loser aside against its
    /// winner rather than forgetting it — its file is still in Drive — so that when the
    /// winner leaves Drive the loser can come back as the song.
    ///
    /// Two copies are the same song when the artist and title agree once folded (case,
    /// accents, apostrophe style, repeated spaces, and a download's <c>(1)</c> copy marker
    /// on the title), and the album agrees too. An album that agrees only once an edition's
    /// aside is dropped ("Parachutes (Deluxe Edition)"), or a copy with no album at all,
    /// counts only when the two lengths agree within <see cref="SameLength"/>, which is
    /// what tells one recording from a live take on a similarly named album.
    ///
    /// Copies are taken best first and each joins the first kept copy it matches directly,
    /// so a loser always matches the copy it lost to, never only through a third.
    /// </summary>
    public static IReadOnlyList<(string LosingId, string WinnerId)> FindLosers(IReadOnlyList<Track> tracks) =>
        [.. tracks
            .GroupBy(track => (Key(track.ArtistName), Key(WithoutCopyMarker(track.Title))))
            .Where(group => group.Count() > 1)
            .SelectMany(group =>
            {
                var kept = new List<Track>();
                var losers = new List<(string, string)>();
                foreach (var track in Ranked(group))
                {
                    var winner = kept.FirstOrDefault(held => SameRecording(held, track));
                    if (winner is null)
                    {
                        kept.Add(track);
                    }
                    else
                    {
                        losers.Add((track.Id, winner.Id));
                    }
                }

                return losers;
            })];

    /// <summary>How far apart two copies' lengths may be and still be one recording when their albums differ.</summary>
    public static readonly TimeSpan SameLength = TimeSpan.FromSeconds(2);

    // Bitrate is the owner's preference; a tie goes to the longer copy (a truncated rip is
    // the likelier loser), then to the one without a copy marker, then the one with an
    // album, then the lower Id, so the same copy survives every rescan.
    private static IEnumerable<Track> Ranked(IEnumerable<Track> group) =>
        group
            .OrderByDescending(track => track.Bitrate)
            .ThenByDescending(track => track.Duration)
            .ThenBy(track => HasCopyMarker(track.Title))
            .ThenBy(track => Key(track.AlbumName).Length == 0)
            .ThenBy(track => track.Id, StringComparer.Ordinal);

    private static bool SameRecording(Track a, Track b)
    {
        var albumA = Key(a.AlbumName);
        var albumB = Key(b.AlbumName);
        if (albumA == albumB)
        {
            return true;
        }

        var looselySame = albumA.Length == 0 || albumB.Length == 0
            || Key(TrackIdentity.Simplify(a.AlbumName)) == Key(TrackIdentity.Simplify(b.AlbumName));
        return looselySame && (a.Duration - b.Duration).Duration() <= SameLength;
    }

    private static bool HasCopyMarker(string title) => WithoutCopyMarker(title).Length != title.Trim().Length;

    // "Yellow (1)" or "Yellow (12)": the suffix a repeated download leaves on a name.
    private static string WithoutCopyMarker(string title)
    {
        var trimmed = title.Trim();
        var open = trimmed.LastIndexOf(" (", StringComparison.Ordinal);
        if (open < 0 || !trimmed.EndsWith(')'))
        {
            return trimmed;
        }

        var inside = trimmed[(open + 2)..^1];
        return inside.Length is > 0 and <= 2 && inside.All(char.IsAsciiDigit) ? trimmed[..open] : trimmed;
    }

    // The suite's fold (case and accents), with apostrophes, quotes and dashes in one
    // style and runs of white space as one space.
    private static string Key(string value)
    {
        var folded = FilterMatch.Fold(value);
        var builder = new System.Text.StringBuilder(folded.Length);
        var space = false;
        foreach (var character in folded)
        {
            if (char.IsWhiteSpace(character))
            {
                space = true;
                continue;
            }

            if (space && builder.Length > 0)
            {
                builder.Append(' ');
            }

            space = false;
            builder.Append(character switch
            {
                '\u2018' or '\u2019' or '\u02BC' or '`' or '\u00B4' => '\'',
                '\u201C' or '\u201D' => '"',
                '\u2013' or '\u2014' => '-',
                _ => character,
            });
        }

        return builder.ToString();
    }
}
