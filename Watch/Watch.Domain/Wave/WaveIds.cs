using System.Security.Cryptography;
using System.Text;

namespace Watch.Domain.Wave;

/// <summary>
/// The ids on Wave's contracts (P14 C1). Score names a track, a playlist, a show, an episode and a state of the library by a
/// digest of its own key (a letter, then sixteen hex digits of a SHA-256 over the letter and the key), so a Drive file id,
/// a streaming service's id or a feed's address is never what the watch holds, logs or sends back, and the same thing keeps
/// the same id from one answer to the next. A streamed track and one the owner has are named the same way, so the id says
/// nothing of where a track lives (A73). It is not secrecy: a key's digest can be searched for. The wrist names its own
/// controls, batches and sittings (<see cref="IsAct"/>).
/// </summary>
public static class WaveIds
{
    public const int DigestLength = 16;

    public const int MaxActLength = 64;

    private const char TrackLetter = 't';
    private const char PlaylistLetter = 'l';
    private const char ShowLetter = 's';
    private const char EpisodeLetter = 'p';
    private const char EditionLetter = 'e';

    /// <summary>A track, by Score's own key for it (the media id its queue and progress book use).</summary>
    public static string Track(string trackKey) => Id(TrackLetter, trackKey);

    public static string Playlist(string playlistKey) => Id(PlaylistLetter, playlistKey);

    /// <summary>A show, by its feed (Score's FeedId).</summary>
    public static string Show(string feedKey) => Id(ShowLetter, feedKey);

    public static string Episode(string episodeKey) => Id(EpisodeLetter, episodeKey);

    /// <summary>One state of one part of the library, by a digest of everything it holds.</summary>
    public static string Edition(string value) => Id(EditionLetter, value);

    public static bool IsTrack(string? id) => Is(id, TrackLetter);

    public static bool IsPlaylist(string? id) => Is(id, PlaylistLetter);

    public static bool IsShow(string? id) => Is(id, ShowLetter);

    public static bool IsEpisode(string? id) => Is(id, EpisodeLetter);

    public static bool IsEdition(string? id) => Is(id, EditionLetter);

    /// <summary>An item of <paramref name="medium"/>'s queue: a track for music, an episode for podcasts.</summary>
    public static bool IsItem(WaveMedium medium, string? id) => medium == WaveMedium.Music ? IsTrack(id) : IsEpisode(id);

    /// <summary>An id the watch chose for a control, a batch or a sitting: 1 to 64 lowercase letters, digits or hyphens.</summary>
    public static bool IsAct(string? id) =>
        id is { Length: > 0 and <= MaxActLength } && id.All(character => character is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    // The letter goes into the hash too, so a track's key that happens to equal an episode's never shares its digest.
    private static string Id(char letter, string value)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{letter}\n{value}"));
        return letter + Convert.ToHexString(hash)[..DigestLength].ToLowerInvariant();
    }

    private static bool Is(string? id, char letter) =>
        id is { Length: DigestLength + 1 } && id[0] == letter && id.Skip(1).All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
