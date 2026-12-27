using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>
/// The service Score streams from: Apple Music, or YouTube Music when it is switched on in Settings (the owner's choices, Dec
/// 2026). Everything else in Score asks <see cref="Current"/> and never names one.
///
/// <para>TIDAL was the service before, and gives other apps half-minute previews only. Its path is kept whole in the
/// <c>Tidal</c> folder and left out of the build. To go back, set <c>StreamFrom</c> to <c>Tidal</c> in
/// Score.Android.csproj, or build with <c>-p:StreamFrom=Tidal</c> to try it.</para>
/// </summary>
public abstract class StreamingService
{
    /// <summary>The one built in.</summary>
    private static readonly StreamingService Usual =
#if TIDAL
        new TidalStreaming();
#else
        new AppleMusicStreaming();
#endif

    /// <summary>The one a switch in Settings puts in its place.</summary>
    private static readonly StreamingService Other = new YouTubeMusicStreaming();

    public static StreamingService Current { get; private set; } = MusicSettingsStore.UsesOtherStreaming ? Other : Usual;

    /// <summary>Raised on the main thread once <see cref="Current"/> has changed.</summary>
    public static event Action? Changed;

    /// <summary>The switch's words, and whether it is on.</summary>
    public static (string Title, string Note, bool On) Switch =>
        ($"Play streamed songs with {Other.Name}", $"Off, they play with {Usual.Name}", Current == Other);

    public static void TurnSwitch(bool on)
    {
        MusicSettingsStore.UsesOtherStreaming = on;
        var chosen = on ? Other : Usual;
        if (chosen != Current)
        {
            Current = chosen;
            Changed?.Invoke();
        }
    }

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

    /// <summary>Where the other services' saved songs are kept, to be found again here.</summary>
    public virtual IReadOnlyList<string> SavedElsewhere => [];

    /// <summary>The key under which it is remembered what each of those became here.</summary>
    public abstract string MoveKey { get; }

    /// <summary>How many of those may be searched for in a day, for a service that counts searches.</summary>
    public virtual int SearchesADay => int.MaxValue;

    public abstract bool IsSignedIn(Context context);

    /// <summary>What Settings says while nobody is signed in: the button's words.</summary>
    public abstract string SignInWords(Context context);

    /// <summary>What Settings says once it is ready to play.</summary>
    public virtual string ReadyWords => $"Signed in to {Name}";

    /// <summary>What has to be done first, as the start of a sentence: "Sign in to …".</summary>
    public virtual string FirstWords => $"Sign in to {Name}";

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

    /// <summary>The player went on by itself to the song at this place in the queue. Only one that is handed the queue does.</summary>
    event Action<int> Moved
    {
        add { }
        remove { }
    }

    StreamEngineState State { get; }

    /// <summary>The state in the service's own words, for the log.</summary>
    string? StateName { get; }

    double PositionSeconds { get; }

    double? DurationSeconds { get; }

    /// <summary>Why a clip is playing in place of the song, or null when it is the whole song.</summary>
    StreamPreview? Preview { get; }

    /// <summary>The whole queue and the place in it of the song about to be loaded, for a player that can go on by itself.</summary>
    void Queue(IReadOnlyList<StreamSong> songs, int current)
    {
    }

    void Load(string songId);

    void Play();

    void Pause();

    void Seek(double seconds);

    void Release();
}
