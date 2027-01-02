using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Storyworthtelling.Cast;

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

    /// <summary>A library was brought over from the service, or taken back out, by a screen that isn't Music's.</summary>
    public static event Action? LibraryBrought;

    public static void SayLibraryBrought() => LibraryBrought?.Invoke();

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

    /// <summary>
    /// Plays its songs on a speaker through the service's own player there. By default it can't, and they are stepped past.
    /// </summary>
    /// <param name="patience">How long the speaker may take to its first sound.</param>
    /// <param name="later">Runs an act on the main thread after a wait, which may be none, and never at once.</param>
    public virtual IStreamEngine OnSpeaker(CastSession session, TimeSpan patience, Action<TimeSpan, Action> later, Action<string> log) =>
        new NoStreamEngine("SPEAKER", patience); // not copy: a log word

    public bool Owns(string? trackId) => trackId?.StartsWith(IdPrefix, StringComparison.Ordinal) == true;

    /// <summary>The service's own id for a song, from Score's.</summary>
    public string RawId(string trackId) => Owns(trackId) ? trackId[IdPrefix.Length..] : trackId;
}
