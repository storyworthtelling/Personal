namespace Codex.Domain.Music;

/// <summary>
/// A streaming service's own player, driven by <see cref="MixedEngine"/>: one song at a time, by the service's id.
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

    /// <summary>The song asked for by <see cref="BringUp"/> waits at its start, or won't come.</summary>
    event Action BroughtUp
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

    /// <summary>The queue was added to or cut while it plays.</summary>
    void Edit(IReadOnlyList<StreamSong> songs, PlaceShift shift)
    {
    }

    /// <summary>
    /// Has the song at this place ready to play later, for a player that takes the screen to start. False when it has no need
    /// to, and then <see cref="BroughtUp"/> isn't told.
    /// </summary>
    bool BringUp(IReadOnlyList<StreamSong> songs, int place) => false;

    /// <summary>How long before the sound is wanted the song at this place has to be asked for; zero to ask only then.</summary>
    TimeSpan NeedsToStart(int place) => TimeSpan.Zero;

    void Load(string songId);

    void Play();

    void Pause();

    void Seek(double seconds);

    void Release();
}

/// <summary>
/// The owner's own files in a queue they share with streamed songs, by their places in it: a run of them, played one into the
/// next without a gap.
/// </summary>
public interface IFileRun
{
    /// <summary>It went on by itself to the song at this place.</summary>
    event Action<int>? Moved;

    event Action? Ended;

    event Action? Failed;

    event Action? StateChanged;

    /// <summary>A call or pulled headphones stopped it, with nobody asking.</summary>
    event Action? TakenAway;

    /// <summary>It was started again where it plays, with nobody asking here. Only a speaker elsewhere in the house can be.</summary>
    event Action GivenBack
    {
        add { }
        remove { }
    }

    StreamEngineState State { get; }

    double PositionSeconds { get; }

    double? DurationSeconds { get; }

    /// <summary>Whether a song is open.</summary>
    bool HasSong { get; }

    /// <summary>Whether the song in hand is the last of the run.</summary>
    bool OnLast { get; }

    /// <summary>Opens the files at these places, the first of them in hand, unless they are open already and not yet heard.</summary>
    void Load(IReadOnlyList<int> places);

    void Play();

    void Pause();

    void Seek(double seconds);

    void Stop();

    /// <summary>The song in hand is at this place now and others come after it; it plays on.</summary>
    void Follow(int place, IReadOnlyList<int> after);

    /// <summary>
    /// Whether it gives way to other apps' sound. Let go of while the streaming service's app comes up under a song, or that
    /// app starting would stop the song early.
    /// </summary>
    void HoldFocus(bool hold);

    /// <summary>Fades the song in hand away under the streamed one that has begun, and holds the focus again.</summary>
    void GiveWay();

    void Release();
}

/// <summary>When a shared queue looks at itself again. The phone stays awake between one look and the next.</summary>
public interface IQueueClock
{
    /// <summary>One look at a time: asking again replaces the last.</summary>
    void In(TimeSpan wait, Action look);

    void Stop();
}
