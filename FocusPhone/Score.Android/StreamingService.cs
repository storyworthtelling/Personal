using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>
/// The service Score streams from: Apple Music (the owner's choice, Dec 2026). Everything else in Score asks
/// <see cref="Current"/> and never names one.
///
/// <para>TIDAL was the service before, and gives other apps half-minute previews only. Its path is kept whole in the
/// <c>Tidal</c> folder and left out of the build. To go back, set <c>StreamFrom</c> to <c>Tidal</c> in
/// Score.Android.csproj, or build with <c>-p:StreamFrom=Tidal</c> to try it.</para>
/// </summary>
public abstract class StreamingService
{
    public static StreamingService Current { get; } =
#if TIDAL
        new TidalStreaming();
#else
        new AppleMusicStreaming();
#endif

    /// <summary>The service's own name, as every sentence about it says it.</summary>
    public abstract string Name { get; }

    /// <summary>What Score's ids for its songs start with, beside Drive's file ids.</summary>
    public abstract string IdPrefix { get; }

    /// <summary>The credential Settings reports on.</summary>
    public abstract string CredentialId { get; }

    /// <summary>The screen that signs in and out.</summary>
    public abstract Type SignInScreen { get; }

    /// <summary>The preferences this service's saved songs are kept in.</summary>
    public abstract string SavedSongs { get; }

    /// <summary>The saved songs of the service before this one, to be found again here; null when there was none.</summary>
    public virtual string? SavedSongsBefore => null;

    public abstract bool IsSignedIn(Context context);

    /// <summary>What Settings says while nobody is signed in: the button's words.</summary>
    public abstract string SignInWords(Context context);

    /// <summary>The catalogue, or null when it can't be asked now (not set up, or nothing reachable).</summary>
    public abstract Task<IStreamingCatalog?> CatalogAsync(Context context, CancellationToken cancellationToken);

    /// <summary>Takes this person's sign-in back from their vault when this phone has none.</summary>
    public abstract Task RestoreAsync(Context context, CancellationToken cancellationToken);

    /// <summary>
    /// Everything a player needs that takes the network, asked off the main thread. What comes back builds the player and
    /// is called on it; null when there is nothing to play with, already logged.
    /// </summary>
    public abstract Task<Func<IStreamEngine>?> PrepareAsync(Android.App.Application application, CancellationToken cancellationToken);

    /// <summary>Whether a player can be built at all in this process; one that can't fails the same way every time.</summary>
    public virtual bool CanPlay => true;

    public bool Owns(string? trackId) => trackId?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;

    /// <summary>The service's own id for a song, from Score's.</summary>
    public string RawId(string trackId) => Owns(trackId) ? trackId[IdPrefix.Length..] : trackId;
}

/// <summary>
/// A streaming service's own player, driven by <see cref="StreamSessionPlayer"/>: one song at a time, by the service's id.
/// Used on the main thread only; it may tell its events from any.
/// </summary>
public interface IStreamEngine
{
    /// <summary>The service's name, for what is logged.</summary>
    string Service { get; }

    /// <summary>How long a start may take before it is said to have never started.</summary>
    TimeSpan Patience { get; }

    /// <summary>A song finished by itself, with its id when the service says which.</summary>
    event Action<string?>? TrackEnded;

    /// <summary>What went wrong, and the service's own code for it when it gave one.</summary>
    event Action<StreamFailure, string?>? PlaybackError;

    event Action? StateChanged;

    /// <summary>The player started or stopped with nobody asking: the phone took the sound for a call, or gave it back.</summary>
    event Action<bool>? PlayingChanged;

    StreamEngineState State { get; }

    /// <summary>The state in the service's own words, for the log.</summary>
    string? StateName { get; }

    double PositionSeconds { get; }

    double? DurationSeconds { get; }

    /// <summary>Why a clip is playing in place of the song, or null when it is the whole song.</summary>
    StreamPreview? Preview { get; }

    void Load(string songId);

    void Play();

    void Pause();

    void Seek(double seconds);

    void Release();
}
