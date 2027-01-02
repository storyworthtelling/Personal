using Android.OS;
using Android.Runtime;
using Codex.Domain.Music;
using Codex.Ui;
using AndroidX.Media3.Common;
using Google.Common.Util.Concurrent;

namespace Score;

/// <summary>
/// Wraps a streaming service's own player (<see cref="IStreamEngine"/>) as an <c>androidx.media3.common.Player</c>
/// so it can back its own <c>MediaSession</c> — Score's Playing screen, the
/// lockscreen, and Bluetooth all talk to a <c>MediaController</c>, which only ever
/// talks to a real Player.
///
/// It also plays the owner's files that share a queue with streamed songs (<see cref="MixedEngine"/>), and stands for a
/// speaker in the house when the queue is on one (<see cref="SpeakerStage"/>), whose speed and volume it then works too.
///
/// A service plays through its own engine and exposes no <c>IPlayer</c> to hand the session, so this builds one.
/// Built on Media3's <c>SimpleBasePlayer</c> rather than implementing the ~100-member
/// <c>Player</c> interface directly: it is the sanctioned base class for exactly this
/// ("host a non-ExoPlayer engine behind a real Player/MediaSession"), needing only
/// <see cref="GetState"/> plus the handful of <c>Handle*</c> overrides for the
/// commands this actually supports.
///
/// Every <c>Handle*</c> override does its work synchronously (calling straight
/// through to the engine, which answers at once) and returns <see cref="ImmediateFuture"/>, since there is no
/// asynchronous step to hand back a real pending future for.
/// </summary>
internal sealed class StreamSessionPlayer : SimpleBasePlayer
{
    private const string LogTag = "StreamSessionPlayer";

    // Every command here has its Handle* below: Media3 throws inside Java, closing the app, for one a player says it takes
    // and doesn't handle. A streaming player has no speed (music plays at 1x), volume, shuffle or repeat here, so a controller
    // that asks for one is passed over.
    private static readonly int[] Commands =
    [
        BasePlayer.InterfaceConsts.CommandPlayPause,
        BasePlayer.InterfaceConsts.CommandPrepare,
        BasePlayer.InterfaceConsts.CommandStop,
        BasePlayer.InterfaceConsts.CommandRelease,
        BasePlayer.InterfaceConsts.CommandSetMediaItem,
        BasePlayer.InterfaceConsts.CommandChangeMediaItems,
        BasePlayer.InterfaceConsts.CommandSeekToDefaultPosition,
        BasePlayer.InterfaceConsts.CommandSeekInCurrentMediaItem,
        BasePlayer.InterfaceConsts.CommandSeekToPreviousMediaItem,
        BasePlayer.InterfaceConsts.CommandSeekToPrevious,
        BasePlayer.InterfaceConsts.CommandSeekToNextMediaItem,
        BasePlayer.InterfaceConsts.CommandSeekToNext,
        BasePlayer.InterfaceConsts.CommandSeekToMediaItem,
        BasePlayer.InterfaceConsts.CommandSeekBack,
        BasePlayer.InterfaceConsts.CommandSeekForward,
        BasePlayer.InterfaceConsts.CommandGetCurrentMediaItem,
        BasePlayer.InterfaceConsts.CommandGetTimeline,
        BasePlayer.InterfaceConsts.CommandGetMetadata,
        BasePlayer.InterfaceConsts.CommandGetAudioAttributes,
        BasePlayer.InterfaceConsts.CommandGetVolume,
        BasePlayer.InterfaceConsts.CommandGetTracks,
    ];

    private static readonly int[] SpeakerCommands =
    [
        BasePlayer.InterfaceConsts.CommandSetSpeedAndPitch,
        BasePlayer.InterfaceConsts.CommandGetDeviceVolume,
        BasePlayer.InterfaceConsts.CommandSetDeviceVolume,
        BasePlayer.InterfaceConsts.CommandSetDeviceVolumeWithFlags,
        BasePlayer.InterfaceConsts.CommandAdjustDeviceVolume,
        BasePlayer.InterfaceConsts.CommandAdjustDeviceVolumeWithFlags,
    ];

    private static readonly DeviceInfo Elsewhere = new DeviceInfo.Builder(DeviceInfo.PlaybackTypeRemote)
        .SetMaxVolume(SpeakerStage.VolumeSteps)!
        .Build()!;

    private readonly MixedEngine engine;
    private readonly Action<IReadOnlyList<MediaItem>> queued;
    private readonly ISpeakerSound? sound;
    private IList<MediaItem> items = [];
    private int current;
    private bool playWhenReady;
    private bool ended;

    // The product last handed to the engine. Media3 sends SetMediaItems then Prepare for every
    // start, and both used to Load: a second Load straight before Play restarts the engine's
    // load of the very track Play was meant for. Prepare now loads only what is not loaded
    // (a fresh item, or the same one again after it ended).
    private string? loadedProductId;

    // How many songs in a row wouldn't play. The queue goes on past them rather than stopping at the first.
    private int troubles;

    // The start being watched (Phase 2, release 1: a stream played nothing and said nothing), polled once a second on
    // the player's looper until it plays, fails or runs out of patience. A failure becomes the session's player error,
    // which Score's screen turns into a dog-ear.
    private readonly Handler watchHandler;
    private StreamStartWatch? watch;
    private PlaybackException? playerError;

    /// <param name="queued">Told the whole queue each time it changes, for whatever plays the files.</param>
    /// <param name="sound">The speaker this stands for, or null on the phone.</param>
    internal StreamSessionPlayer(
        Looper applicationLooper, MixedEngine engine, Action<IReadOnlyList<MediaItem>> queued, ISpeakerSound? sound = null) : base(applicationLooper)
    {
        this.engine = engine;
        this.queued = queued;
        this.sound = sound;
        watchHandler = new Handler(applicationLooper);
        // An engine may tell these on a thread of its own and Media3 refuses a player touched off its looper. A handler apart from
        // the watch's, which StopWatching empties.
        var events = new Handler(applicationLooper);
        // With the song it was, since a tap may have moved on by the time this is heard.
        engine.TrackEnded += _ => events.Post(Ending(loadedProductId));
        engine.StateChanged += () => events.Post(InvalidateState);
        engine.PlaybackError += (failure, code) => events.Post(() => OnPlaybackError(failure, code));
        engine.PlayingChanged += playing => events.Post(() => OnPlayingChanged(playing));
        engine.Moved += index => events.Post(() => OnMoved(index));
        Rehearse();
    }

    // Both shapes of state, empty and with a song queued twice, built once in C# before Java asks: a throw here reaches the caller's
    // catch and Score goes on without streaming, where one inside Java's own call takes the whole app down with no log line.
    private void Rehearse()
    {
        _ = GetState();
        var song = new MediaItem.Builder().SetMediaId("rehearsal")!.Build()!;
        items = [song, song];
        try
        {
            _ = GetState();
        }
        finally
        {
            items = [];
        }
    }

    private MediaItem? Item => current < items.Count ? items[current] : null;

    /// <summary>The active item's media id, or null when nothing is loaded — used by
    /// <see cref="PlaybackService"/> to know whether it is safe to idle this player
    /// when the other source becomes active.</summary>
    public string? ActiveMediaId => Item?.MediaId;

    protected override State GetState()
    {
        var builder = new State.Builder()
            .SetAvailableCommands(new PlayerCommands.Builder().AddAll(sound is null ? Commands : [.. Commands, .. SpeakerCommands])!.Build()!)!
            .SetPlayWhenReady(playWhenReady, BasePlayer.InterfaceConsts.PlayWhenReadyChangeReasonUserRequest)!
            .SetContentPositionMs((long)(engine.PositionSeconds * 1000))!;
        if (sound is not null)
        {
            builder.SetDeviceInfo(Elsewhere)!
                .SetDeviceVolume(sound.Volume)!
                .SetIsDeviceMuted(sound.Muted)!
                .SetPlaybackParameters(new PlaybackParameters(sound.Speed));
        }

        if (Item is null)
        {
            return BuildState(builder.SetPlaybackState(BasePlayer.InterfaceConsts.StateIdle)!);
        }

        if (playerError is not null)
        {
            // Media3 holds a player with an error to the idle state.
            builder.SetPlayerError(playerError)!.SetPlaybackState(BasePlayer.InterfaceConsts.StateIdle);
        }
        else
        {
            // Buffering while the service is still fetching, so the screen does not draw a ready bar that never moves.
            builder.SetPlaybackState(
                ended ? BasePlayer.InterfaceConsts.StateEnded
                : engine.State == StreamEngineState.Loading ? BasePlayer.InterfaceConsts.StateBuffering
                : BasePlayer.InterfaceConsts.StateReady);
        }

        var durationUs = engine.DurationSeconds is { } seconds
            ? (long)(seconds * 1_000_000)
            : global::AndroidX.Media3.Common.C.TimeUnset;
        // The place in the queue is part of each uid: Media3 refuses a playlist holding one twice, and a queue may.
        builder.SetPlaylist(items.Select((queued, at) => BuildItem(new MediaItemData.Builder($"{at}:{queued.MediaId}")
            .SetMediaItem(queued)!
            .SetDurationUs(at == current ? durationUs : global::AndroidX.Media3.Common.C.TimeUnset)!)).ToList());
        builder.SetCurrentMediaItemIndex(current);

        return BuildState(builder);
    }

    // Media3 1.5's binding looks for a build() returning Object, which neither builder has, so its own Build() throws
    // NoSuchMethodError. These ask for the one Java has.
    private static State BuildState(State.Builder builder) =>
        Built<State>(builder, "()Landroidx/media3/common/SimpleBasePlayer$State;");

    private static MediaItemData BuildItem(MediaItemData.Builder builder) =>
        Built<MediaItemData>(builder, "()Landroidx/media3/common/SimpleBasePlayer$MediaItemData;");

    private static T Built<T>(Java.Lang.Object builder, string signature) where T : class, IJavaObject
    {
        var type = JNIEnv.GetObjectClass(builder.Handle);
        try
        {
            var build = JNIEnv.GetMethodID(type, "build", signature);
            var built = JNIEnv.CallObjectMethod(builder.Handle, build);
            GC.KeepAlive(builder);
            return Java.Lang.Object.GetObject<T>(built, JniHandleOwnership.TransferLocalRef)
                ?? throw new InvalidOperationException($"{typeof(T).Name}’s builder built nothing.");
        }
        finally
        {
            JNIEnv.DeleteLocalRef(type);
        }
    }

    protected override IListenableFuture HandlePrepare()
    {
        Android.Util.Log.Debug(LogTag, "HandlePrepare");
        if (Item is { } activeItem && loadedProductId != ProductId(activeItem))
        {
            Load(activeItem);
        }

        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleSetPlayWhenReady(bool playWhenReady)
    {
        Android.Util.Log.Debug(LogTag, $"HandleSetPlayWhenReady({playWhenReady})");
        this.playWhenReady = playWhenReady;
        if (playWhenReady)
        {
            engine.Play();
            if (Item is not null && !ended && watch is null)
            {
                Watch();
            }
        }
        else
        {
            engine.Pause();
        }

        InvalidateState();
        return ImmediateFuture.Instance;
    }

    /// <summary>Something the speaker says about itself changed.</summary>
    internal void Refresh() => InvalidateState();

    protected override IListenableFuture HandleSetPlaybackParameters(PlaybackParameters playbackParameters) =>
        Sound(speaker => speaker.SetSpeed(playbackParameters.Speed));

    protected override IListenableFuture HandleSetDeviceVolume(int deviceVolume, int flags) =>
        Sound(speaker => speaker.SetVolume(deviceVolume));

    protected override IListenableFuture HandleIncreaseDeviceVolume(int flags) =>
        Sound(speaker => speaker.SetVolume(speaker.Volume + 1));

    protected override IListenableFuture HandleDecreaseDeviceVolume(int flags) =>
        Sound(speaker => speaker.SetVolume(speaker.Volume - 1));

    protected override IListenableFuture HandleSetDeviceMuted(bool muted, int flags) =>
        Sound(speaker => speaker.SetMuted(muted));

    private ImmediateFuture Sound(Action<ISpeakerSound> act)
    {
        if (sound is not null)
        {
            act(sound);
            InvalidateState();
        }

        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleSeek(int mediaItemIndex, long positionMs, int seekCommand)
    {
        Android.Util.Log.Debug(LogTag, $"HandleSeek({positionMs}ms)");
        var seek = StreamSeek.To(mediaItemIndex, positionMs, current, items.Count);
        if (seek.ChangesTrack || (ended && seek != StreamSeek.Nowhere))
        {
            GoTo(seek.Track);
        }
        if (seek.PositionMs > 0 || seek is { Track: >= 0, ChangesTrack: false })
        {
            engine.Seek(seek.PositionMs / 1000.0);
        }

        InvalidateState();
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleSetMediaItems(
        IList<MediaItem> mediaItems, int startIndex, long startPositionMs)
    {
        // Copied out of Java's list, which is only lent for this call.
        items = [.. mediaItems];
        current = items.Count > 0 ? Math.Clamp(startIndex, 0, items.Count - 1) : 0;
        ended = false;
        troubles = 0;
        playerError = null;
        StopWatching();
        engine.Take(Songs());
        Android.Util.Log.Debug(LogTag, $"HandleSetMediaItems: active={Item?.MediaId}, {items.Count} queued");
        if (Item is { } activeItem)
        {
            Load(activeItem);
            if (startPositionMs > 0) // TIME_UNSET, from the start, is below zero
            {
                engine.Seek(startPositionMs / 1000.0);
            }
        }

        InvalidateState();
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleAddMediaItems(int index, IList<MediaItem> mediaItems)
    {
        var at = Math.Clamp(index, 0, items.Count);
        var empty = items.Count == 0;
        items = [.. items.Take(at), .. mediaItems, .. items.Skip(at)];
        Edited(empty ? 0 : null, PlaceShift.Adding(at, mediaItems.Count));
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleRemoveMediaItems(int fromIndex, int toIndex)
    {
        var from = Math.Clamp(fromIndex, 0, items.Count);
        var to = Math.Clamp(toIndex, from, items.Count);
        if (from == to)
        {
            return ImmediateFuture.Instance;
        }

        items = [.. items.Take(from), .. items.Skip(to)];
        Edited(null, PlaceShift.Removing(from, to));
        return ImmediateFuture.Instance;
    }

    // The queue as the engine takes it: a file has no id of the service's.
    private IReadOnlyList<StreamSong> Songs()
    {
        queued([.. items]);
        var service = StreamingService.Current;
        return [.. items.Select(item => new StreamSong(
            service.Owns(item.MediaId) ? service.RawId(item.MediaId!) : string.Empty, item.MediaMetadata?.Title?.ToString() ?? string.Empty))];
    }

    // The song playing plays on. When it is the one taken out, the song that took its place does.
    private void Edited(int? start, PlaceShift shift)
    {
        var moved = start ?? shift.Moved(current);
        current = Math.Clamp(moved ?? shift.At, 0, Math.Max(0, items.Count - 1));
        if (items.Count == 0)
        {
            StopWatching();
            engine.Pause();
            engine.Take(Songs());
            loadedProductId = null;
        }
        else if (moved is null || start is not null)
        {
            engine.Take(Songs());
            GoTo(current);
        }
        else
        {
            engine.Edit(Songs(), current, shift);
        }

        InvalidateState();
    }

    // Score never moves or replaces a song in a running queue; Media3 may still ask, and a refusal would close the app.
    protected override IListenableFuture HandleMoveMediaItems(int fromIndex, int toIndex, int newIndex) => ImmediateFuture.Instance;

    protected override IListenableFuture HandleReplaceMediaItems(int fromIndex, int toIndex, IList<MediaItem> mediaItems) =>
        ImmediateFuture.Instance;

    protected override IListenableFuture HandleStop()
    {
        Android.Util.Log.Debug(LogTag, "HandleStop");
        playWhenReady = false;
        engine.Pause();
        InvalidateState();
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleRelease()
    {
        Android.Util.Log.Debug(LogTag, "HandleRelease");
        StopWatching();
        engine.Release();
        return ImmediateFuture.Instance;
    }

    private void Load(MediaItem activeItem)
    {
        playerError = null;
        loadedProductId = ProductId(activeItem);
        engine.Go(current);
    }

    // Loads another song of the queue, and plays it when the one before was playing.
    private void GoTo(int track)
    {
        current = track;
        ended = false;
        StopWatching();
        Load(items[track]);
        if (playWhenReady)
        {
            engine.Play();
            Watch();
        }
    }

    // The player is already on the next song: only Score's place in the queue has to follow.
    private void OnMoved(int index)
    {
        if (index < 0 || index >= items.Count)
        {
            return;
        }

        current = index;
        ended = false;
        troubles = 0;
        loadedProductId = ProductId(items[index]);
        StopWatching();
        if (playWhenReady && engine.State != StreamEngineState.Playing)
        {
            Watch(); // it took over before it sounded
        }

        InvalidateState();
    }

    private Action Ending(string? productId) => () => OnTrackEnded(productId);

    private void OnTrackEnded(string? productId)
    {
        Android.Util.Log.Debug(LogTag, "TrackEnded");
        if (productId != loadedProductId)
        {
            return; // a song already skipped past
        }

        if (StreamSeek.AfterEnd(current, items.Count) is { } next)
        {
            GoTo(next);
            InvalidateState();
            return;
        }

        StopWatching();
        engine.Pause();
        loadedProductId = null;
        ended = true;
        playWhenReady = false;
        InvalidateState();
    }

    // The service's player stopped for a call, or went on after it: Score's button and the lock screen follow.
    private void OnPlayingChanged(bool playing)
    {
        playWhenReady = playing;
        InvalidateState();
    }

    private void OnPlaybackError(StreamFailure failure, string? errorCode)
    {
        HeadLog.Warn(LogTag, StreamStartLine.Failed(engine.Service, failure, errorCode));
        StopWatching();
        Trouble(failure, file: errorCode == MixedEngine.FileFailed);
    }

    private void Watch()
    {
        watch = new StreamStartWatch(DateTimeOffset.UtcNow, engine.Patience);
        watchHandler.PostDelayed(Look, WatchEveryMs);
    }

    private void Look()
    {
        if (watch is not { } current)
        {
            return;
        }

        switch (current.Observe(engine.State, engine.PositionSeconds, DateTimeOffset.UtcNow))
        {
            case StreamStartVerdict.Playing:
                troubles = 0;
                SayPlayed(DateTimeOffset.UtcNow - current.StartedAt);
                watch = null;
                break;
            case StreamStartVerdict.NeverStarted:
                HeadLog.Warn(LogTag, StreamStartLine.NeverStarted(engine.Service, engine.StateName));
                watch = null;
                engine.Pause(); // one that starts after all would play under the notice
                Trouble(StreamFailure.NeverStarted, file: !StreamingService.Current.Owns(Item?.MediaId));
                break;
            default:
                InvalidateState(); // buffering ends without an event when the position starts to move
                watchHandler.PostDelayed(Look, WatchEveryMs);
                break;
        }
    }

    /// <summary>
    /// Raised on the main thread, once a process for each reason, when the service plays a clip in place of the song. A
    /// preview is no failure (it plays), so it can't travel as the session's player error; Score's screen, in the same
    /// process, hears it here.
    /// </summary>
    public static event Action<StreamPreview>? PreviewPlayed;

    private static readonly HashSet<StreamPreview> PreviewsSaid = [];

    private void SayPlayed(TimeSpan took)
    {
        var line = StreamStartLine.Played(engine.Service, took, engine.PositionSeconds, engine.DurationSeconds, engine.Preview);
        if (engine.Preview is not { } preview)
        {
            HeadLog.Info(LogTag, line);
            return;
        }

        HeadLog.Warn(LogTag, line);
        if (PreviewPlayed is { } heard && PreviewsSaid.Add(preview))
        {
            heard(preview);
        }
    }

    private const long WatchEveryMs = 1_000;

    private void StopWatching()
    {
        watch = null;
        watchHandler.RemoveCallbacksAndMessages(null);
    }

    /// <summary>
    /// Raised on the main thread when a streamed song wouldn't play and the queue went on without it, so Score's screen can
    /// say so. The session has no error then: it is playing.
    /// </summary>
    public static event Action<StreamFailure>? SteppedOver;

    // One song that won't play doesn't end a playlist.
    private void Trouble(StreamFailure failure, bool file)
    {
        if (sound is not null && !file)
        {
            // What a speaker can't play is stepped past however many there are, and counted once behind the dog-ear.
            sound.PassedOver(Item?.MediaMetadata?.Title?.ToString() ?? string.Empty);
            if (StreamSeek.AfterEnd(current, items.Count) is { } after)
            {
                playWhenReady = true;
                GoTo(after);
            }
            else
            {
                engine.Pause();
                loadedProductId = null;
                ended = true;
                playWhenReady = false;
            }

            InvalidateState();
            return;
        }

        troubles++;
        var queue = new MixedQueue([.. items.Select(item => StreamingService.Current.Owns(item.MediaId))]);
        if (queue.PastTrouble(current, troubles) is not { } next)
        {
            Fail(failure, file);
            return;
        }

        if (!file)
        {
            SteppedOver?.Invoke(failure);
        }

        playWhenReady = true;
        GoTo(next);
        InvalidateState();
    }

    private void Fail(StreamFailure failure, bool file)
    {
        engine.Pause();
        loadedProductId = null;
        playWhenReady = false;
        // A file's failure carries no word, so nothing blames the streaming service for it.
        playerError = new PlaybackException(file ? null : StreamFailures.Word(failure), null, PlaybackException.ErrorCodeRemoteError);
        InvalidateState();
    }

    private static string ProductId(MediaItem mediaItem) => mediaItem.MediaId ?? string.Empty;
}
