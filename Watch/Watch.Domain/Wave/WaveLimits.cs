namespace Watch.Domain.Wave;

/// <summary>
/// How much one Wave message carries (P14 C1). Both ends hold to these: Score cuts to them before it encodes, and
/// <see cref="WaveCodec"/> refuses a message past any of them. They are chosen, not measured: each page is sized so its
/// fullest form (every list at its limit, every name at its longest in three-byte characters) stays under
/// <see cref="MaxBytes"/>, the budget Dash's messages keep, well inside the 100 KB the Data Layer documents for a data item.
/// </summary>
public static class WaveLimits
{
    /// <summary>The most one encoded message may be.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>Tracks on one page of the library.</summary>
    public const int TracksPerPage = 40;

    /// <summary>Playlists on one page.</summary>
    public const int PlaylistsPerPage = 5;

    /// <summary>Tracks one playlist names: a longer one is cut, in its own order.</summary>
    public const int PlaylistTracks = 500;

    /// <summary>Episodes on one page.</summary>
    public const int EpisodesPerPage = 50;

    /// <summary>Pages of any one part of the library at most.</summary>
    public const int LibraryPages = 1000;

    /// <summary>Items in one queue.</summary>
    public const int QueueItems = 500;

    /// <summary>Things heard in one batch of signals.</summary>
    public const int Signals = 100;

    /// <summary>Shows with settings of their own.</summary>
    public const int Shows = 200;

    /// <summary>Equalizer bands.</summary>
    public const int Bands = 16;

    /// <summary>The most one band may lift or cut, in millibels.</summary>
    public const int BandGain = 3000;

    /// <summary>A track's or an episode's title: characters.</summary>
    public const int Title = 100;

    /// <summary>An artist, an album, an album artist, a show's title or a playlist's name: characters.</summary>
    public const int Name = 80;

    /// <summary>A genre: characters.</summary>
    public const int Genre = 40;

    /// <summary>The highest track number.</summary>
    public const int Number = 999;

    /// <summary>The highest disc number.</summary>
    public const int Disc = 99;

    /// <summary>The fastest tempo a track may carry, in beats a minute.</summary>
    public const int Bpm = 400;

    /// <summary>The slowest and the fastest playback, in thousandths (Score's own 0.5× to 3×).</summary>
    public const int SlowestRate = 500;

    public const int FastestRate = 3000;

    /// <summary>The loudest volume; the quietest is 0.</summary>
    public const int Loudest = 100;

    /// <summary>The longest track, episode, position or resume point.</summary>
    public static readonly TimeSpan Length = TimeSpan.FromHours(24);

    /// <summary>A track's or an episode's art, shrunk on the phone to fit: bytes. Written as base64 it stays under <see cref="MaxBytes"/>.</summary>
    public const int ArtBytes = 24 * 1024;
}
