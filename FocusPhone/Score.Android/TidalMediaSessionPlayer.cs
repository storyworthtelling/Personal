using Android.OS;
using Android.Runtime;
using Codex.Domain.Music;
using Codex.Ui;
using AndroidX.Media3.Common;
using Google.Common.Util.Concurrent;

namespace Score;

/// <summary>
/// Wraps a <see cref="TidalPlaybackBridge"/> as an <c>androidx.media3.common.Player</c>
/// so it can back its own <c>MediaSession</c> — Score's Playing screen, the
/// lockscreen, and Bluetooth all talk to a <c>MediaController</c>, which only ever
/// talks to a real Player, never to <see cref="TidalPlaybackBridge"/> directly.
///
/// TIDAL's <c>Player</c> owns its own internal ExoPlayer and never exposes it, so
/// there is no existing <c>IPlayer</c> to hand the session — this has to build one.
/// Built on Media3's <c>SimpleBasePlayer</c> rather than implementing the ~100-member
/// <c>Player</c> interface directly: it is the sanctioned base class for exactly this
/// ("host a non-ExoPlayer engine behind a real Player/MediaSession"), needing only
/// <see cref="GetState"/> plus the handful of <c>Handle*</c> overrides for the
/// commands this actually supports.
///
/// Every <c>Handle*</c> override does its work synchronously (calling straight
/// through to <see cref="TidalPlaybackBridge"/>, which is itself synchronous — see
/// its own remarks) and returns <see cref="ImmediateFuture"/>, since there is no
/// asynchronous step to hand back a real pending future for.
/// </summary>
public sealed class TidalMediaSessionPlayer : SimpleBasePlayer
{
    private const string LogTag = "TidalMediaSessionPlayer";

    // Every command here has its Handle* below: Media3 throws inside Java, closing the app, for one a player says it takes
    // and doesn't handle. TIDAL's player has no speed, volume, shuffle or repeat, so those aren't here and a controller that
    // asks for one is passed over.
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

    private readonly TidalPlaybackBridge bridge;
    private IList<MediaItem> items = [];
    private int current;
    private bool playWhenReady;
    private bool ended;

    // The product last handed to the engine. Media3 sends SetMediaItems then Prepare for every
    // start, and both used to Load: a second Load straight before Play restarts the engine's
    // load of the very track Play was meant for. Prepare now loads only what is not loaded
    // (a fresh item, or the same one again after it ended).
    private string? loadedProductId;

    // The start being watched (Phase 2, release 1: TIDAL played nothing and said nothing), polled once a second on
    // the player's looper until it plays, fails or runs out of patience. A failure becomes the session's player error,
    // which Score's screen turns into a dog-ear.
    private readonly Handler watchHandler;
    private TidalStartWatch? watch;
    private PlaybackException? playerError;

    public TidalMediaSessionPlayer(Looper applicationLooper, TidalPlaybackBridge bridge) : base(applicationLooper)
    {
        this.bridge = bridge;
        watchHandler = new Handler(applicationLooper);
        // TIDAL tells these on a thread of its own and Media3 refuses a player touched off its looper. A handler apart from
        // the watch's, which StopWatching empties.
        var events = new Handler(applicationLooper);
        bridge.TrackEnded += productId => events.Post(() => OnTrackEnded(productId));
        bridge.StateChanged += _ => events.Post(InvalidateState);
        bridge.PlaybackError += (failure, code) => events.Post(() => OnPlaybackError(failure, code));
        Rehearse();
    }

    // Both shapes of state, empty and with a song queued twice, built once in C# before Java asks: a throw here reaches the caller's
    // catch and Score goes on without TIDAL, where one inside Java's own call takes the whole app down with no log line.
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
            .SetAvailableCommands(new PlayerCommands.Builder().AddAll(Commands)!.Build()!)!
            .SetPlayWhenReady(playWhenReady, BasePlayer.InterfaceConsts.PlayWhenReadyChangeReasonUserRequest)!
            .SetContentPositionMs((long)(bridge.PositionSeconds * 1000))!;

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
            // Buffering while TIDAL is still fetching, so the screen does not draw a ready bar that never moves.
            builder.SetPlaybackState(
                ended ? BasePlayer.InterfaceConsts.StateEnded
                : TidalEngine.IsLoading(bridge.StateName) ? BasePlayer.InterfaceConsts.StateBuffering
                : BasePlayer.InterfaceConsts.StateReady);
        }

        var durationUs = bridge.DurationSeconds is { } seconds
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
            bridge.Play();
            if (Item is not null && !ended && watch is null)
            {
                Watch();
            }
        }
        else
        {
            bridge.Pause();
        }

        InvalidateState();
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleSeek(int mediaItemIndex, long positionMs, int seekCommand)
    {
        Android.Util.Log.Debug(LogTag, $"HandleSeek({positionMs}ms)");
        var seek = TidalSeek.To(mediaItemIndex, positionMs, current, items.Count);
        if (seek.ChangesTrack || (ended && seek != TidalSeek.Nowhere))
        {
            GoTo(seek.Track);
        }
        if (seek.PositionMs > 0 || seek is { Track: >= 0, ChangesTrack: false })
        {
            bridge.Seek(seek.PositionMs / 1000f);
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
        playerError = null;
        StopWatching();
        Android.Util.Log.Debug(LogTag, $"HandleSetMediaItems: active={Item?.MediaId}, {items.Count} queued");
        if (Item is { } activeItem)
        {
            Load(activeItem);
        }

        InvalidateState();
        return ImmediateFuture.Instance;
    }

    // Setting a list is the same command as editing one, so Media3 may ask for these. Score always sets the whole run, so an
    // edit leaves the queue as it is rather than closing the app.
    protected override IListenableFuture HandleAddMediaItems(int index, IList<MediaItem> mediaItems) => ImmediateFuture.Instance;

    protected override IListenableFuture HandleMoveMediaItems(int fromIndex, int toIndex, int newIndex) => ImmediateFuture.Instance;

    protected override IListenableFuture HandleReplaceMediaItems(int fromIndex, int toIndex, IList<MediaItem> mediaItems) =>
        ImmediateFuture.Instance;

    protected override IListenableFuture HandleRemoveMediaItems(int fromIndex, int toIndex) => ImmediateFuture.Instance;

    protected override IListenableFuture HandleStop()
    {
        Android.Util.Log.Debug(LogTag, "HandleStop");
        playWhenReady = false;
        bridge.Pause();
        InvalidateState();
        return ImmediateFuture.Instance;
    }

    protected override IListenableFuture HandleRelease()
    {
        Android.Util.Log.Debug(LogTag, "HandleRelease");
        StopWatching();
        bridge.Release();
        return ImmediateFuture.Instance;
    }

    private void Load(MediaItem activeItem)
    {
        playerError = null;
        loadedProductId = ProductId(activeItem);
        bridge.Load(loadedProductId);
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
            bridge.Play();
            Watch();
        }
    }

    private void OnTrackEnded(string? productId)
    {
        Android.Util.Log.Debug(LogTag, "TrackEnded");
        if (productId is not null && productId != loadedProductId)
        {
            return; // a song already skipped past
        }

        if (TidalSeek.AfterEnd(current, items.Count) is { } next)
        {
            GoTo(next);
            InvalidateState();
            return;
        }

        StopWatching();
        loadedProductId = null;
        ended = true;
        playWhenReady = false;
        InvalidateState();
    }

    private void OnPlaybackError(TidalFailure failure, string? errorCode)
    {
        HeadLog.Warn(LogTag, TidalStartLine.Failed(failure, errorCode));
        StopWatching();
        Fail(failure);
    }

    private void Watch()
    {
        watch = new TidalStartWatch(DateTimeOffset.UtcNow);
        watchHandler.PostDelayed(Look, WatchEveryMs);
    }

    private void Look()
    {
        if (watch is not { } current)
        {
            return;
        }

        var state = bridge.StateName;
        switch (current.Observe(state, bridge.PositionSeconds, DateTimeOffset.UtcNow))
        {
            case TidalStartVerdict.Playing:
                SayPlayed(DateTimeOffset.UtcNow - current.StartedAt);
                watch = null;
                break;
            case TidalStartVerdict.NeverStarted:
                HeadLog.Warn(LogTag, TidalStartLine.NeverStarted(state));
                watch = null;
                Fail(TidalFailure.NeverStarted);
                break;
            default:
                InvalidateState(); // buffering ends without an event when the position starts to move
                watchHandler.PostDelayed(Look, WatchEveryMs);
                break;
        }
    }

    /// <summary>
    /// Raised on the main thread, once a process for each reason, when TIDAL plays a clip in place of the song. A
    /// preview is no failure (it plays), so it can't travel as the session's player error; Score's screen, in the same
    /// process, hears it here.
    /// </summary>
    public static event Action<TidalPreview>? PreviewPlayed;

    private static readonly HashSet<TidalPreview> PreviewsSaid = [];

    private void SayPlayed(TimeSpan took)
    {
        var line = TidalStartLine.Played(took, bridge.PositionSeconds, bridge.DurationSeconds, bridge.Preview);
        if (bridge.Preview is not { } preview)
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

    private void Fail(TidalFailure failure)
    {
        loadedProductId = null;
        playWhenReady = false;
        playerError = new PlaybackException(TidalFailures.Word(failure), null, PlaybackException.ErrorCodeRemoteError);
        InvalidateState();
    }

    // Score's TIDAL Track.Id carries a "tidal:{id}" prefix (see TidalCatalogClient) so
    // it can sit in the same catalog as Drive file ids without colliding; the SDK's
    // MediaProduct wants just the raw id.
    private static string ProductId(MediaItem mediaItem) =>
        mediaItem.MediaId is { } id && id.StartsWith("tidal:", StringComparison.Ordinal)
            ? id["tidal:".Length..]
            : mediaItem.MediaId ?? string.Empty;
}
