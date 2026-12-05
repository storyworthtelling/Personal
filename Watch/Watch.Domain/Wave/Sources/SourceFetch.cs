namespace Watch.Domain.Wave.Sources;

/// <summary>
/// How the watch fetches one held source over its own network (W-6.1.2, A17, A83): an owned track from Drive's media address
/// for its file, with the read-only token as a bearer header, a hidden-track part clipped to its range; an episode from its own
/// address, with no token. Nothing is written to disk. Its <see cref="object.ToString"/> is a redaction, so it is never logged.
/// </summary>
public sealed record SourceRequest(string Address, bool Bearer, TimeSpan Start, TimeSpan Length)
{
    public override string ToString() => "SourceRequest { [where it lives] }";
}

/// <summary>Why a fetch was turned away.</summary>
public enum SourceTrouble
{
    /// <summary>The token was refused (401): let it go, and fetch once more with a fresh one.</summary>
    Refused,

    /// <summary>The file is not there for this account (403, 404, 410).</summary>
    Gone,

    /// <summary>Anything else.</summary>
    Failed,
}

/// <summary>
/// The player names an item by an address of Wave's own (<see cref="ItemAddress"/>), never where it lives, so nothing the
/// player or the media session holds or shows says it; the one HTTP seam turns it into the real request as it is opened.
/// </summary>
public static class SourceFetch
{
    /// <summary>The scheme of an item's address in the player.</summary>
    public const string Scheme = "wave"; // not copy: the player's own address scheme

    /// <summary>Drive's media address for a file, as Score's own player fetches it.</summary>
    public const string DriveMedia = "https://www.googleapis.com/drive/v3/files/{0}?alt=media"; // not copy: Drive's media address

    private const string Prefix = Scheme + "://";

    /// <exception cref="ArgumentException">Not a track's or an episode's id.</exception>
    public static string ItemAddress(string id) =>
        WaveIds.IsTrack(id) || WaveIds.IsEpisode(id) ? Prefix + id : throw new ArgumentException("Only a track or an episode has an address.", nameof(id));

    /// <summary>The item an address of Wave's own names, or null for anything else.</summary>
    public static string? IdOf(string? address)
    {
        if (address is null || !address.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var id = address[Prefix.Length..];
        return WaveIds.IsTrack(id) || WaveIds.IsEpisode(id) ? id : null;
    }

    /// <summary>The request for a held source, or null for one that names no whereabouts.</summary>
    public static SourceRequest? For(SourceMessage? held) => held switch
    {
        TrackSource track => new SourceRequest(string.Format(System.Globalization.CultureInfo.InvariantCulture, DriveMedia, track.File), true, track.Start, track.Length),
        EpisodeSource episode => new SourceRequest(episode.Address, false, TimeSpan.Zero, TimeSpan.Zero),
        _ => null,
    };

    public static SourceTrouble TroubleOf(int status) => status switch
    {
        401 => SourceTrouble.Refused,
        403 or 404 or 410 => SourceTrouble.Gone,
        _ => SourceTrouble.Failed,
    };

    /// <summary>Whether to fetch once more: only after a refused token, and only once.</summary>
    public static bool Again(SourceTrouble trouble, bool already) => trouble == SourceTrouble.Refused && !already;
}
