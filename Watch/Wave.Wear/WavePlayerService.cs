using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Hardware;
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
///
/// <para>Cadence tempo (P14 C5, W-6.1.9): while it is on, music plays on the watch and the owner has said yes, the step counter
/// is read and the meter's cadence handed to <see cref="CadenceTempo"/> each tick; a stretch is applied through Media3's
/// playback parameters with the pitch kept, and a crossfade fades through to a queued track near the new tempo
/// (<see cref="TempoFade"/>), the queue edited as a play next is. The decisions are the domain's; the step counter is let go
/// the moment any of the three stops being true. Since D4 (PC3) Beat's session leads while it has told Wave a beat lately
/// (<see cref="TempoLead"/>, <see cref="BeatTempoReceiver"/>), over the step counter and whether or not tempo is on.</para>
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
    private readonly CadenceMeter meter = new CadenceMeter();
    private readonly CadenceTempo tempo = new CadenceTempo();
    private TempoFrom following = TempoFrom.None;
    private SensorManager? sensors;
    private Steps? steps;
    private Java.Lang.Runnable? fader;
    private long fadeFrom;
    private string? fadeTo;
    private int fadeRate;
    private bool faded;
    private IExoPlayer? player;
    private MediaSession? session;
    private WaveResolver? resolver;
    private Handler? handler;
    private Java.Lang.Runnable? ticker;
    private Java.Lang.Runnable? redrawer;
    private WaveMedium medium;
    private string? begun;
    private string? fetchedAgain;
    private int rate = PlaybackRate.Recorded;
    private ResumeTick? lastTick;
    private DateTimeOffset? lastTold;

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
        var refused = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        new Handler(Looper.MainLooper!).Post(() =>
        {
            try
            {
                application.StartService(new Intent(application, typeof(WavePlayerService)));
            }
            catch (Java.Lang.IllegalStateException failure)
            {
                // Android refuses a service started from the background (a tile with nothing in front): said, and the start
                // comes to nothing rather than ending the app (the release C fix round, finding 6).
                WaveLog.Quiet("WAVE the player couldn’t be started from the background", failure);
                refused.TrySetResult();
            }
        });
        try
        {
            var first = await Task.WhenAny(waiting, refused.Task).WaitAsync(WaveWaits.PlayerReady);
            return first == waiting ? await waiting : null;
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

        sensors = GetSystemService(SensorService) as SensorManager;
        handler = new Handler(Looper.MainLooper!);
        ticker = new Java.Lang.Runnable(Tick);
        fader = new Java.Lang.Runnable(Fade);
        redrawer = new Java.Lang.Runnable(() => NowPlayingTileService.Refresh(this));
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
        Unheard();
        if (handler is not null && ticker is not null)
        {
            handler.RemoveCallbacks(ticker);
        }
        if (handler is not null && fader is not null)
        {
            handler.RemoveCallbacks(fader);
        }
        if (handler is not null && redrawer is not null)
        {
            handler.RemoveCallbacks(redrawer);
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
        // The item being left keeps its point before another takes its place (the release C fix round, finding 2).
        KeepResume(send: true);
        lastTick = null;
        lastTold = null;
        Leave(ended: false);
        StopFade();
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
        RefreshTile();
    }

    // ---- the player's own events ----

    private void Transitioned(MediaItem? item, int reason)
    {
        // By now the player's position is the new item's: the item left keeps the point its last tick saw (finding 2).
        var left = WristResume.Leaving(lastTick, item?.MediaId);
        lastTick = null;
        lastTold = null;
        Leave(ended: reason == BasePlayer.InterfaceConsts.MediaItemTransitionReasonAuto);
        if (left is not null)
        {
            KeepPoint(left, send: true);
        }
        if (player is null || item?.MediaId is not { } id)
        {
            return;
        }
        // An item the player moved on to by itself or by a skip starts at its point in the shared queue, as a start does; a
        // start has already placed its own.
        if (reason is BasePlayer.InterfaceConsts.MediaItemTransitionReasonAuto or BasePlayer.InterfaceConsts.MediaItemTransitionReasonSeek
            && WristResume.StartAt(WaveSession.Playback.Queue(medium), id, Length(id)) is var from && from > TimeSpan.Zero)
        {
            player.SeekTo((long)from.TotalMilliseconds);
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
        Report();
        RefreshTile();
        WristStarter.Ahead(this, medium, id);
    }

    // The owner's play or pause (play-when-ready), not the player going quiet to fetch: the point, the report and the tile
    // follow it (the release C fix round, finding 7).
    private void PlayingChanged(bool playing)
    {
        if (!playing)
        {
            KeepResume(send: true);
        }
        Listen();
        Report();
        RefreshTile();
    }

    // Sound actually coming out or stopping, a rebuffer included: the count begins and the step counter follows.
    private void Moving(bool playing)
    {
        if (playing)
        {
            Began();
        }
        Listen();
    }

    // The tile is asked once a run of changes settles, not once per change.
    private void RefreshTile()
    {
        if (handler is null || redrawer is null)
        {
            return;
        }
        handler.RemoveCallbacks(redrawer);
        handler.PostDelayed(redrawer, (long)WaveWaits.TileSettles.TotalMilliseconds);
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
            var after = WristPlan.AtEnd(queue, id, WaveSession.Library, reach.Near, Held);
            if (after.Skipped > 0)
            {
                // A run with the phone away goes on past what needs it (Phase 2, release 1); the count is all that is said.
                WaveLog.Info(WaveLogLines.SteppedOver(after.Skipped));
            }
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
            await WaveLogRelay.Alongside(context);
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
        KeepPoint(new ResumeTick(id, Position()), send);
    }

    // One point kept: never one in an item's first seconds, which would win the merge over a real one (finding 2).
    private void KeepPoint(ResumeTick point, bool send)
    {
        if (!WristResume.Worth(point.Position))
        {
            return;
        }
        var queue = WaveSession.Playback.Resumed(WristPlan.MediumOf(point.Item), point.Item, point.Position, DateTimeOffset.UtcNow);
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
        Task.Run(async () =>
        {
            await WaveSession.Link.TellAsync(context, report);
            await WaveLogRelay.Alongside(context);
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE reporting what plays stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    private void Tick()
    {
        if (player is not null && player.IsPlaying)
        {
            var now = DateTimeOffset.UtcNow;
            listening.At(Position(), now);
            if (player.CurrentMediaItem?.MediaId is { } id)
            {
                lastTick = new ResumeTick(id, Position());
                // An episode tells its point every few minutes while it plays (finding 9).
                if (WristResume.Due(medium, lastTick.Position, lastTold, now))
                {
                    lastTold = now;
                    KeepPoint(lastTick, send: true);
                }
            }
        }
        Listen();
        FollowSteps();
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
        var applied = speed.Rate;
        if (medium == WaveMedium.Music && (WaveSession.TempoOn || TempoLead.Leads(WaveSession.BeatCue, Elapsed())))
        {
            // A new track is stretched toward the tempo, as far as 5% (A84); before a tempo has settled it plays as started.
            tempo.Arrived(TrackOf(id));
            applied = tempo.Target is null ? speed.Rate : tempo.Rate;
        }
        Stretch(applied);
        player.SkipSilenceEnabled = speed.SkipSilence;
    }

    // The speed in the wire's thousandths, the pitch kept: Media3 stretches rather than resamples when the pitch is 1.
    private void Stretch(int thousandths)
    {
        if (player is not null)
        {
            player.PlaybackParameters = new PlaybackParameters(thousandths / (float)PlaybackRate.Recorded, 1f);
        }
    }

    // ---- cadence tempo (P14 C5) ----

    // The step counter is read only while tempo is on, music plays on the watch and the owner said yes; let go otherwise.
    private void Listen()
    {
        var wanted = WaveSession.TempoOn
            && medium == WaveMedium.Music
            && player is { IsPlaying: true }
            && CheckSelfPermission(Manifest.Permission.ActivityRecognition) == Permission.Granted;
        if (wanted && steps is null && sensors?.GetDefaultSensor(SensorType.StepCounter) is { } counter)
        {
            steps = new Steps(meter);
            if (!sensors.RegisterListener(steps, counter, SensorDelay.Normal))
            {
                WaveLog.Warn("WAVE the step counter didn’t answer");
                steps = null;
            }
        }
        else if (!wanted && steps is not null)
        {
            Unheard();
        }
    }

    private void Unheard()
    {
        if (steps is not null)
        {
            sensors?.UnregisterListener(steps);
            steps = null;
        }
        meter.Clear();
        WaveSession.Cadence = null;
    }

    // One reading of the cadence, decided by the domain and applied here; turned off, the music goes back to as it was started.
    // Since D4 the beat comes from Beat's session while Beat has told one lately, ahead of the step counter and whether or not
    // Match your steps is on (TempoLead); where it comes from is said as it changes.
    private void FollowSteps()
    {
        if (player?.CurrentMediaItem?.MediaId is not { } id || fadeTo is not null)
        {
            return;
        }
        var now = Elapsed();
        var input = TempoLead.Choose(WaveSession.TempoOn, WaveSession.BeatCue, now, steps is null ? null : meter.StepsPerMinute(now));
        Follows(input.From);
        if (input.From == TempoFrom.None)
        {
            if (tempo.Target is not null)
            {
                tempo.Off();
                Speed(id);
            }
            return;
        }
        if (medium != WaveMedium.Music || (input.From == TempoFrom.Steps && steps is null))
        {
            return;
        }
        if (input.From == TempoFrom.Steps)
        {
            WaveSession.Cadence = input.Cadence;
        }
        var step = tempo.Heard(input.Cadence, TrackOf(id), Queued(id), DateTimeOffset.UtcNow);
        switch (step.Move)
        {
            case TempoMove.Stretch:
                Stretch(step.Rate);
                break;
            case TempoMove.Crossfade when step.Next is { } next:
                fadeTo = next;
                fadeRate = step.Rate;
                faded = false;
                fadeFrom = SystemClock.ElapsedRealtime();
                Fade();
                break;
        }
    }

    private void Follows(TempoFrom from)
    {
        if (from != following)
        {
            following = from;
            WaveLog.Info(WaveLogLines.TempoFollows(from));
        }
    }

    // One step of the fade through (5–6 s): down, over to the track near the tempo at the half, and up again.
    private void Fade()
    {
        if (player is null || fadeTo is not { } next)
        {
            return;
        }
        var elapsed = TimeSpan.FromMilliseconds(SystemClock.ElapsedRealtime() - fadeFrom);
        if (!faded && TempoFade.Switched(elapsed))
        {
            faded = true;
            OverTo(next);
        }
        if (TempoFade.Done(elapsed))
        {
            StopFade();
            return;
        }
        player.Volume = (float)TempoFade.Volume(elapsed);
        handler?.PostDelayed(fader!, (long)TempoFade.Step.TotalMilliseconds);
    }

    private void StopFade()
    {
        if (handler is not null && fader is not null)
        {
            handler.RemoveCallbacks(fader);
        }
        fadeTo = null;
        faded = false;
        if (player is not null)
        {
            player.Volume = 1f;
        }
    }

    // At the fade's middle: the track near the tempo goes next in the shared queue, as a play next does, and the player goes on
    // to it at the new speed. The track faded away from is dropped from the count rather than counted as a skip.
    private void OverTo(string next)
    {
        if (player?.CurrentMediaItem?.MediaId is not { } id)
        {
            return;
        }
        var change = QueueEdits.PlayNext(WaveSession.Playback.Queue(medium), next, id, WaveSide.Watch, DateTimeOffset.UtcNow);
        if (change.Refusal != QueueRefusal.None)
        {
            Unfaded(id);
            return;
        }
        var held = WaveSession.Playback.Edited(change.Queue);
        QueueChanged(held.Medium);
        if (player.HasNextMediaItem)
        {
            listening.Drop();
            begun = null;
            player.SeekToNextMediaItem();
            Stretch(fadeRate);
        }
        else
        {
            Unfaded(id);
        }
        var context = ApplicationContext!;
        Task.Run(async () =>
        {
            if ((await WaveSession.Link.AskAsync(context, held)).Answer is WaveQueue merged)
            {
                WaveSession.Playback.Heard(merged);
            }
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE sending the tempo's queue stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);
    }

    // The fade didn't move the player (fix round, finding 11): the track playing is stretched as the tempo now says, so the
    // tempo's rate is the player's own.
    private void Unfaded(string id)
    {
        if (tempo.Unfaded(TrackOf(id)) is { Move: TempoMove.Stretch } step)
        {
            Stretch(step.Rate);
        }
    }

    private static TempoTrack? TrackOf(string id) => WaveSession.Library.Track(id) is { } track ? new TempoTrack(track.Id, track.Bpm) : null;

    // The queued tracks after the one playing that the watch can play itself: what a crossfade may go to.
    private static List<TempoTrack> Queued(string id)
    {
        var items = WaveSession.Playback.Queue(WaveMedium.Music).Items;
        var at = items.ToList().FindIndex(entry => entry.Id == id);
        return items.Skip(at + 1).Where(entry => Held(entry.Id)).Select(entry => TrackOf(entry.Id)).OfType<TempoTrack>().ToList();
    }

    // The step counter's own clock: elapsed real time, which its readings are stamped with.
    private static TimeSpan Elapsed() => TimeSpan.FromTicks(SystemClock.ElapsedRealtimeNanos() / 100);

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

    // The step counter's readings, a running count since the watch started, stamped on the same clock as Elapsed.
    private sealed class Steps(CadenceMeter meter) : Java.Lang.Object, ISensorEventListener
    {
        public void OnSensorChanged(SensorEvent? e)
        {
            if (e?.Values is { Count: > 0 } values)
            {
                meter.Add((long)values[0], TimeSpan.FromTicks(e.Timestamp / 100));
            }
        }

        public void OnAccuracyChanged(Sensor? sensor, SensorStatus accuracy)
        {
        }
    }

    // The player's events, on the main thread, handed to the service.
    private sealed class Events(WavePlayerService service) : Java.Lang.Object, IPlayerListener
    {
        public void OnMediaItemTransition(MediaItem? mediaItem, int reason) => service.Transitioned(mediaItem, reason);

        public void OnIsPlayingChanged(bool isPlaying) => service.Moving(isPlaying);

        public void OnPlayWhenReadyChanged(bool playWhenReady, int reason) => service.PlayingChanged(playWhenReady);

        public void OnPlaybackStateChanged(int playbackState) => service.StateChanged(playbackState);

        public void OnPlayerError(PlaybackException? error) => service.Failed(error);
    }
}
