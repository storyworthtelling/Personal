using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using AndroidX.Media3.Session;
using Watch.Domain;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Wave.Wear;

/// <summary>
/// Wave's player on the watch (W-6.1.1, W-6.1.2, W-6.1.8; P14 C3): Media3's player inside a media session, so headphones'
/// buttons and the system's own controls reach it, kept in the foreground while it plays. It holds the item playing and the
/// next one only (<see cref="WristPlan.Window"/>), fetched ahead a minute and no more than <see cref="WaveBuffer.Bytes"/>, in
/// its own memory: nothing is written to disk (A17). Every byte comes through one HTTP factory, resolved from Wave's own
/// item address by the one HTTP seam (<see cref="WaveResolver"/>), which adds the read-only token for an owned track. What it
/// plays it reports to Score, keeps each item's resume point in the shared queue, and counts for the taste profile
/// (<see cref="WristListening"/>, sent as <see cref="SignalBatches"/>' batches), the watch's own plays only. Everything that
/// touches the player runs on the main thread; what asks the phone runs on the pool.
/// </summary>
[Service(Name = WatchIdentity.WavePlayerName, Exported = true, ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
[IntentFilter(["androidx.media3.session.MediaSessionService"])]
public sealed class WavePlayerService : MediaSessionService
{
    // Back within this far into an item starts it again rather than going to the one before (as Score's player does).
    private static readonly TimeSpan RestartWithin = TimeSpan.FromSeconds(3);

    private static readonly Lock Gate = new();
    private static WavePlayerService? current;
    private static TaskCompletionSource<WavePlayerService> ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private readonly WristListening listening = new(WaveSession.NewAct);
    private IExoPlayer? player;
    private MediaSession? session;
    private WaveResolver? resolver;
    private Handler? handler;
    private Java.Lang.Runnable? ticker;
    private WaveMedium medium;
    private string? begun;
    private string? fetchedAgain;
    private int rate = PlaybackRate.Recorded;

    /// <summary>The player, if it is running.</summary>
    internal static WavePlayerService? Current
    {
        get
        {
            lock (Gate)
            {
                return current;
            }
        }
    }

    /// <summary>The player, started if it isn't, waited for at most <see cref="WaveWaits.PlayerReady"/>; null if it didn't come. Off the main thread.</summary>
    internal static async Task<WavePlayerService?> ReadyAsync(Context context)
    {
        Task<WavePlayerService> waiting;
        lock (Gate)
        {
            if (current is { } running)
            {
                return running;
            }
            waiting = ready.Task;
        }
        var application = context.ApplicationContext ?? context;
        new Handler(Looper.MainLooper!).Post(() => application.StartService(new Intent(application, typeof(WavePlayerService))));
        try
        {
            return await waiting.WaitAsync(WaveWaits.PlayerReady);
        }
        catch (TimeoutException failure)
        {
            WaveLog.Quiet("WAVE the player didn’t start in time", failure);
            return null;
        }
    }

    public override void OnCreate()
    {
        base.OnCreate();
        // Media3 writes a playback error to logcat whole, its causes' messages and the stream's address with it: its log is
        // off before the player exists (P14 C4), and Wave's own line says what happened.
        AndroidX.Media3.Common.Util.Log.LogLevel = AndroidX.Media3.Common.Util.Log.LogLevelOff;
        AndroidX.Media3.Common.Util.Log.SetLogStackTraces(false);
        resolver = new WaveResolver(WaveSession.Sources, WaveSession.Tokens(this));
        var http = new DefaultHttpDataSource.Factory()
            .SetConnectTimeoutMs((int)WaveWaits.Fetch.TotalMilliseconds)!
            .SetReadTimeoutMs((int)WaveWaits.Fetch.TotalMilliseconds)!
            .SetAllowCrossProtocolRedirects(true)!;
        var fetching = new ResolvingDataSource.Factory(http, resolver);
        var lookAhead = new DefaultLoadControl.Builder()
            .SetBufferDurationsMs(Ms(WaveBuffer.Least), Ms(WaveBuffer.Ahead), Ms(WaveBuffer.ToStart), Ms(WaveBuffer.ToResume))!
            .SetTargetBufferBytes(WaveBuffer.Bytes)!
            .SetPrioritizeTimeOverSizeThresholds(false)!
            .Build()!;
        var attributes = new AudioAttributes.Builder()
            .SetUsage(C.UsageMedia)!
            .SetContentType(C.AudioContentTypeMusic)!
            .Build()!;
        player = new ExoPlayerBuilder(this)
            .SetMediaSourceFactory(new DefaultMediaSourceFactory(fetching))!
            .SetLoadControl(lookAhead)!
            .SetAudioAttributes(attributes, true)!
            .SetHandleAudioBecomingNoisy(true)!
            .SetWakeMode(C.WakeModeNetwork)!
            .Build()!;
        player.AddListener(new Events(this));
        session = new MediaSession.Builder(this, player).Build()!;
        AddSession(session);

        handler = new Handler(Looper.MainLooper!);
        ticker = new Java.Lang.Runnable(Tick);
        handler.PostDelayed(ticker, (long)WaveWaits.Redraw.TotalMilliseconds);
        lock (Gate)
        {
            current = this;
            ready.TrySetResult(this);
        }
    }

    public override MediaSession? OnGetSession(MediaSession.ControllerInfo? controllerInfo) => session;

    public override void OnTaskRemoved(Intent? rootIntent)
    {
        if (player is null || !player.PlayWhenReady || player.MediaItemCount == 0)
        {
            StopSelf();
        }
        base.OnTaskRemoved(rootIntent);
    }

    public override void OnDestroy()
    {
        lock (Gate)
        {
            current = null;
            ready = new TaskCompletionSource<WavePlayerService>(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        Leave(ended: false);
        KeepResume(send: false);
        if (handler is not null && ticker is not null)
        {
            handler.RemoveCallbacks(ticker);
        }
        session?.Release();
        session = null;
        player?.Release();
        player = null;
        base.OnDestroy();
    }

    // ---- what Now playing asks, on the main thread ----

    /// <summary>What the watch plays, or null when it holds nothing.</summary>
    internal NowPlaying? Now()
    {
        if (player?.CurrentMediaItem?.MediaId is not { Length: > 0 } item)
        {
            return null;
        }
        var rate = (int)Math.Round((player.PlaybackParameters?.Speed ?? 1f) * PlaybackRate.Recorded);
        return new NowPlaying(
            WaveSide.Watch, WristPlan.MediumOf(item), item, Position(), player.PlayWhenReady && player.PlaybackState != BasePlayer.InterfaceConsts.StateEnded,
            Math.Clamp(rate, WaveLimits.SlowestRate, WaveLimits.FastestRate), WatchAudio.Level(this));
    }

    /// <summary>Starts an item from a place: the item and, when its whereabouts are held, the next one.</summary>
    internal void Start(StartHere start)
    {
        if (player is null)
        {
            return;
        }
        Leave(ended: false);
        medium = start.Medium;
        fetchedAgain = null;
        var window = WristPlan.Window(WaveSession.Playback.Queue(start.Medium), start.Item, Held);
        var from = PodcastPlayback.ResumeFrom(start.From, Length(start.Item));
        player.SetMediaItems(window.Select(Item).ToList(), 0, (long)from.TotalMilliseconds);
        rate = start.Rate;
        Speed(start.Item);
        player.PlayWhenReady = start.Playing;
        player.Prepare();
        WaveSession.Said = null;
        Report();
    }

    /// <summary>A touch on Now playing, or a button on the headphones through the session.</summary>
    internal void Act(HereCommand command)
    {
        if (player is null)
        {
            return;
        }
        switch (command)
        {
            case HereCommand.Play:
                player.Play();
                break;
            case HereCommand.Pause:
                player.Pause();
                break;
            case HereCommand.Next when player.HasNextMediaItem:
                player.SeekToNextMediaItem();
                break;
            case HereCommand.Next:
                Leave(ended: false);
                AfterEnd();
                break;
            case HereCommand.Previous:
                Previous();
                break;
        }
    }

    /// <summary>
    /// The queue was edited on the wrist (P14 C4): the item after the one playing is the queue's next again, so a play next or
    /// a removal is what follows. The item playing plays on, even when it was itself removed.
    /// </summary>
    internal void QueueChanged(WaveMedium edited)
    {
        if (player is null || edited != medium || player.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var after = player.CurrentMediaItemIndex + 1;
        if (player.MediaItemCount > after)
        {
            player.RemoveMediaItems(after, player.MediaItemCount);
        }
        var window = WristPlan.Window(WaveSession.Playback.Queue(medium), id, Held);
        if (window.Count > 1)
        {
            player.AddMediaItem(Item(window[1]));
        }
    }

    /// <summary>A move to the phone landed: the phone counts the play from here, and the watch lets it go (A20).</summary>
    internal void HandedToPhone()
    {
        listening.Drop();
        begun = null;
        KeepResume(send: false);
        player?.Stop();
        player?.ClearMediaItems();
        Report();
    }

    // ---- the player's own events ----

    private void Transitioned(MediaItem? item, int reason)
    {
        Leave(ended: reason == BasePlayer.InterfaceConsts.MediaItemTransitionReasonAuto);
        if (player is null || item?.MediaId is not { } id)
        {
            return;
        }
        // Only the item playing and the next one are held: what played goes, and the one after is added when it is known.
        if (player.CurrentMediaItemIndex > 0)
        {
            player.RemoveMediaItems(0, player.CurrentMediaItemIndex);
        }
        var window = WristPlan.Window(WaveSession.Playback.Queue(medium), id, Held);
        if (window.Count > 1 && player.MediaItemCount < 2)
        {
            player.AddMediaItem(Item(window[1]));
        }
        Speed(id);
        Began();
        KeepResume(send: true);
        Report();
        WristStarter.Ahead(this, medium, id);
    }

    private void PlayingChanged(bool playing)
    {
        if (playing)
        {
            Began();
        }
        else
        {
            KeepResume(send: true);
        }
        Report();
    }

    private void StateChanged(int state)
    {
        if (state != BasePlayer.InterfaceConsts.StateEnded)
        {
            return;
        }
        Leave(ended: true);
        AfterEnd();
        Report();
    }

    // A fetch turned away: a refused token is let go wherever it is held and the item fetched once more; anything else is
    // said plainly, and the phone plays it when the watch has no token and the phone is near (WristStart).
    private void Failed(PlaybackException? error)
    {
        // Said by a plain line alone: a playback error's own trace carries its causes' messages, which can name a host.
        WaveLog.Warn("WAVE the player stopped on an error");
        if (player?.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var trouble = SourceFetch.TroubleOf(StatusOf(error));
        if (SourceFetch.Again(trouble, fetchedAgain == id) && resolver?.Used(id) is { } refused)
        {
            fetchedAgain = id;
            WaveSession.Tokens(this).Refused(refused);
            player.Prepare();
            return;
        }

        var start = new StartHere(medium, id, Position(), true, PlaybackRate.Recorded);
        var context = ApplicationContext!;
        Task.Run(async () =>
        {
            var reach = await WaveSession.Link.ReachAsync(context);
            var source = WaveSession.Sources.For(id);
            var token = WristStart.NeedsToken(source) ? await WristStarter.TokenAsync(context) : null;
            var decision = WristStart.Decide(source, token, reach.Near, reach.Reachable);
            if (decision.Step == StartStep.OnPhone)
            {
                var remote = new WaveRemote(WaveSession.NewAct(), RemoteCommand.Play) { Item = start.Item, Medium = start.Medium };
                await WaveSession.Link.AskAsync(context, remote);
                return;
            }
            WaveSession.Said = decision.Step == StartStep.Say ? decision.Sentence : WaveWords.CantPlay;
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE deciding after an error stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // ---- the rest of the queue ----

    // The watch played what it held to its end: the next, here; a phone-only one, on the near phone; or it needs the phone.
    private void AfterEnd()
    {
        if (player?.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var queue = WaveSession.Playback.Queue(medium);
        var context = ApplicationContext!;
        var held = medium;
        Task.Run(async () =>
        {
            var reach = await WaveSession.Link.ReachAsync(context);
            var after = WristPlan.AtEnd(queue, id, WaveSession.Library, reach.Near);
            switch (after.Kind)
            {
                case AfterKind.PlayHere:
                    var from = queue.Items.FirstOrDefault(entry => entry.Id == after.Next)?.Resume ?? TimeSpan.Zero;
                    WaveSession.Said = await WristStarter.StartAsync(context, new StartHere(held, after.Next!, from, true, PlaybackRate.Recorded));
                    break;
                case AfterKind.PlayOnPhone:
                    await WaveSession.Link.AskAsync(context, new WaveRemote(WaveSession.NewAct(), RemoteCommand.Play) { Item = after.Next, Medium = held });
                    break;
                case AfterKind.NeedsPhone:
                    WaveSession.Said = WaveWords.NeedsPhone;
                    break;
            }
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE going on after the end stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // Back: to the item's start, or within its first moments to the queue's item before it.
    private void Previous()
    {
        if (player is null || player.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var items = WaveSession.Playback.Queue(medium).Items;
        var at = items.ToList().FindIndex(entry => entry.Id == id);
        if (Position() > RestartWithin || at <= 0)
        {
            player.SeekTo(0);
            return;
        }
        var before = new StartHere(medium, items[at - 1].Id, TimeSpan.Zero, player.PlayWhenReady, PlaybackRate.Recorded);
        var context = ApplicationContext!;
        Task.Run(async () => WaveSession.Said = await WristStarter.StartAsync(context, before)).ContinueWith(
            static done => WaveLog.Quiet("WAVE going back stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // ---- what the watch tells Score ----

    // A play began on the watch: counted from here (the watch's own plays only, W-6.1.8).
    private void Began()
    {
        if (player is null || !player.IsPlaying || player.CurrentMediaItem?.MediaId is not { } id || id == begun)
        {
            return;
        }
        begun = id;
        listening.Began(id, Length(id), DateTimeOffset.UtcNow);
    }

    // The play was left or ran off the end: what it comes to waits to be told to Score, in batches it keeps until kept.
    private void Leave(bool ended)
    {
        if (begun is null)
        {
            return;
        }
        begun = null;
        var heard = listening.Left(DateTimeOffset.UtcNow, TimeZoneInfo.Local, ended);
        if (heard.Count == 0)
        {
            return;
        }
        WaveSession.Signals.Add(heard);
        var context = ApplicationContext!;
        Task.Run(async () =>
        {
            if (WaveSession.Signals.Next() is { } batch
                && (await WaveSession.Link.AskAsync(context, batch)).Answer is SignalsKept kept)
            {
                WaveSession.Signals.Kept(kept);
            }
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE telling what the wrist heard stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // The item's resume point, in the queue both devices hold (no new revision), and told to Score when asked to.
    private void KeepResume(bool send)
    {
        if (player?.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var queue = WaveSession.Playback.Resumed(medium, id, Position(), DateTimeOffset.UtcNow);
        if (!send)
        {
            return;
        }
        var context = ApplicationContext!;
        Task.Run(async () =>
        {
            if ((await WaveSession.Link.AskAsync(context, queue)).Answer is WaveQueue merged)
            {
                WaveSession.Playback.Heard(merged);
            }
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE keeping the queue's place stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // What the watch plays, as one more of the run of reports (A20), so a move to the phone takes it up where it is.
    private void Report()
    {
        var report = WaveSession.Playback.Report(Now(), DateTimeOffset.UtcNow);
        var context = ApplicationContext!;
        Task.Run(() => WaveSession.Link.TellAsync(context, report)).ContinueWith(
            static done => WaveLog.Quiet("WAVE reporting what plays stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    private void Tick()
    {
        if (player is not null && player.IsPlaying)
        {
            listening.At(Position(), DateTimeOffset.UtcNow);
        }
        handler?.PostDelayed(ticker!, (long)WaveWaits.Redraw.TotalMilliseconds);
    }

    // An item's speed and skip-silence (W-6.1.3, A18): an episode's show's own, else the phone's, as wave/settings said;
    // music as it was started.
    private void Speed(string id)
    {
        if (player is null)
        {
            return;
        }
        var speed = PodcastPlayback.For(medium, WaveSession.Library.Episode(id)?.Show, WaveSession.Playback.Settings, rate);
        player.SetPlaybackSpeed(speed.Rate / (float)PlaybackRate.Recorded);
        player.SkipSilenceEnabled = speed.SkipSilence;
    }

    // ---- the items ----

    // An item as the player holds it: Wave's own address, never where it lives (the resolver turns it into the request), its
    // words for the system's media controls, and a hidden-track part's clip.
    private static MediaItem Item(string id)
    {
        var known = WaveSession.Library.Item(id);
        var metadata = new MediaMetadata.Builder()
            .SetTitle(known?.Title ?? WaveWords.Untitled)!
            .SetArtist(known?.Artist ?? string.Empty)!
            .Build()!;
        var builder = new MediaItem.Builder()
            .SetMediaId(id)!
            .SetUri(SourceFetch.ItemAddress(id))!
            .SetMediaMetadata(metadata)!;
        if (WaveSession.Sources.For(id) is TrackSource { Length: var length, Start: var start } && length > TimeSpan.Zero)
        {
            builder.SetClippingConfiguration(new MediaItem.ClippingConfiguration.Builder()
                .SetStartPositionMs((long)start.TotalMilliseconds)!
                .SetEndPositionMs((long)(start + length).TotalMilliseconds)!
                .Build()!);
        }
        return builder.Build()!;
    }

    private static bool Held(string id) => WaveSession.Sources.For(id) is TrackSource or EpisodeSource;

    private static TimeSpan Length(string id) => WaveSession.Library.Item(id)?.Length ?? TimeSpan.Zero;

    private TimeSpan Position()
    {
        var milliseconds = Math.Max(0, player?.CurrentPosition ?? 0);
        var position = TimeSpan.FromMilliseconds(milliseconds);
        return position > WaveLimits.Length ? WaveLimits.Length : position;
    }

    private static int Ms(TimeSpan span) => (int)span.TotalMilliseconds;

    // The HTTP status behind a fetch the server turned away, 0 for anything else.
    private static int StatusOf(PlaybackException? error)
    {
        for (Java.Lang.Throwable? cause = error; cause is not null; cause = cause.Cause)
        {
            if (cause is HttpDataSourceInvalidResponseCodeException refused)
            {
                return refused.ResponseCode;
            }
        }
        return 0;
    }

    // The player's events, on the main thread, handed to the service.
    private sealed class Events(WavePlayerService service) : Java.Lang.Object, IPlayerListener
    {
        public void OnMediaItemTransition(MediaItem? mediaItem, int reason) => service.Transitioned(mediaItem, reason);

        public void OnIsPlayingChanged(bool isPlaying) => service.PlayingChanged(isPlaying);

        public void OnPlaybackStateChanged(int playbackState) => service.StateChanged(playbackState);

        public void OnPlayerError(PlaybackException? error) => service.Failed(error);
    }
}
