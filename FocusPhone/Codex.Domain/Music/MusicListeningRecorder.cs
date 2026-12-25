namespace Codex.Domain.Music;

/// <summary>
/// Turns the music player's per-tick state into <see cref="ListeningEvent"/>s. Deliberately driven by
/// polling (the Android head samples the controller each second) rather than deep Media3 transition
/// callbacks: when the playing track id changes, the outgoing track is finalized into a
/// <see cref="TrackPlay"/> whose completed-vs-skipped outcome is decided by how far it got — so both a
/// natural auto-advance and a manual early skip are read correctly. Stateful but pure and unit-tested;
/// the Android side only feeds it readings and persists what it returns.
/// </summary>
public sealed class MusicListeningRecorder
{
    // Within this window of the end, a track that hands off to the next one counts as finished even if the
    // last sampled position was a beat short of the true end (ticker granularity + the player advancing).
    private static readonly TimeSpan EndWindow = TimeSpan.FromSeconds(2);

    private readonly Func<DateTimeOffset> now;

    private IReadOnlyList<Track> selection = [];
    private PlaybackLaunch launch;
    private string sessionId = string.Empty;
    private string? currentId;
    private TimeSpan lastPosition;
    private TimeSpan duration;
    private bool wasAlreadyComplete;
    private bool hasInFlight;

    // The item a play was handed to the watch from (P14 C2): while it stays the player's current one (paused), it is not
    // taken for a new play here.
    private string? handedOver;

    public MusicListeningRecorder(Func<DateTimeOffset>? clock = null) => now = clock ?? (() => DateTimeOffset.Now);

    /// <summary>The kill switch — off, the recorder finalizes nothing and derives no events.</summary>
    public bool LearningEnabled { get; set; } = true;

    /// <summary>
    /// Starts a new listening sitting for a freshly-launched selection. Any track still in flight from a
    /// prior selection is finalized first (a switch). <paramref name="wasComplete"/> resolves whether the
    /// starting track is a replay of something already finished.
    /// </summary>
    public IReadOnlyList<ListeningEvent> BeginSelection(
        IReadOnlyList<Track> tracks, int startIndex, PlaybackLaunch launch, Func<string, bool> wasComplete)
    {
        var carried = FinalizeCurrent();

        handedOver = null;
        selection = tracks;
        this.launch = launch;
        sessionId = Guid.NewGuid().ToString("N");

        var startId = startIndex >= 0 && startIndex < tracks.Count ? tracks[startIndex].Id : null;
        currentId = startId;
        lastPosition = TimeSpan.Zero;
        duration = startId is null ? TimeSpan.Zero : tracks[startIndex].Duration;
        wasAlreadyComplete = startId is not null && wasComplete(startId);
        hasInFlight = startId is not null;

        return carried;
    }

    /// <summary>
    /// Songs added to the queue after the selection began (Add to the end, Play next, a radio's next batch), so their
    /// plays are counted as part of the same sitting. A song already in the selection is not added twice.
    /// </summary>
    public void Extend(IEnumerable<Track> tracks)
    {
        var held = selection.Select(track => track.Id).ToHashSet(StringComparer.Ordinal);
        selection = [.. selection, .. tracks.Where(track => held.Add(track.Id))];
    }

    /// <summary>Feeds one sample of the player state; finalizes the previous track when the id changes.</summary>
    public IReadOnlyList<ListeningEvent> Observe(string? mediaId, TimeSpan position, TimeSpan trackDuration)
    {
        if (!LearningEnabled)
        {
            currentId = mediaId;
            hasInFlight = false;
            return [];
        }

        if (mediaId != currentId)
        {
            var carried = FinalizeCurrent();
            if (mediaId != handedOver)
            {
                handedOver = null;
            }
            currentId = mediaId;
            lastPosition = position;
            duration = trackDuration > TimeSpan.Zero ? trackDuration : ResolveDuration(mediaId);
            wasAlreadyComplete = false; // an auto-advanced track is not a replay
            hasInFlight = mediaId is not null && mediaId != handedOver;
            return carried;
        }

        lastPosition = position;
        if (trackDuration > TimeSpan.Zero)
        {
            duration = trackDuration;
        }

        return [];
    }

    /// <summary>Finalizes the in-flight track — call when playback stops or the app leaves the foreground.</summary>
    public IReadOnlyList<ListeningEvent> Stop() => FinalizeCurrent();

    /// <summary>
    /// The play in flight on <paramref name="mediaId"/> moved to the watch (P14 C2, A20): it is dropped here, uncounted, since
    /// the device that takes it up counts it, and the paused item it leaves behind is not taken for a new play while it
    /// stays the player's current one. Anything else in flight is left alone.
    /// </summary>
    public void HandOver(string mediaId)
    {
        if (currentId != mediaId)
        {
            return;
        }
        handedOver = mediaId;
        hasInFlight = false;
    }

    /// <summary>
    /// A play moved here from the watch mid-way (P14 C2): anything in flight is finalized first, then the play is tracked from
    /// <paramref name="position"/> in a sitting of its own, as a selection of <paramref name="tracks"/> from
    /// <paramref name="index"/>, so the phone counts it from here on. Not a replay: the play was already under way.
    /// </summary>
    public IReadOnlyList<ListeningEvent> TakeOver(IReadOnlyList<Track> tracks, int index, TimeSpan position, PlaybackLaunch launch)
    {
        var carried = BeginSelection(tracks, index, launch, id => false);
        if (hasInFlight)
        {
            lastPosition = position;
        }
        if (!LearningEnabled)
        {
            hasInFlight = false;
        }
        return carried;
    }

    private IReadOnlyList<ListeningEvent> FinalizeCurrent()
    {
        if (!LearningEnabled || !hasInFlight || currentId is null)
        {
            Reset();
            return [];
        }

        var track = selection.FirstOrDefault(t => t.Id == currentId);
        if (track is null)
        {
            Reset();
            return [];
        }

        var trackDuration = duration > TimeSpan.Zero ? duration : track.Duration;
        var reachedEnd = trackDuration > TimeSpan.Zero && lastPosition >= trackDuration - EndWindow;
        var timestamp = now();
        var play = new TrackPlay(
            track, launch, lastPosition, trackDuration, reachedEnd, wasAlreadyComplete,
            timestamp.Hour, sessionId, timestamp);

        var events = SignalDeriver.Derive(play, LearningEnabled);
        Reset();
        return events;
    }

    private TimeSpan ResolveDuration(string? mediaId) =>
        selection.FirstOrDefault(t => t.Id == mediaId)?.Duration ?? TimeSpan.Zero;

    private void Reset()
    {
        currentId = null;
        hasInFlight = false;
        lastPosition = TimeSpan.Zero;
        duration = TimeSpan.Zero;
        wasAlreadyComplete = false;
    }
}
