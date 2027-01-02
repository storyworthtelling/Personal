using Codex.Ui;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using AndroidX.Media3.Session;
using Codex.Infrastructure.Music;
using Score.Google;
using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;

namespace Score;

/// <summary>
/// Background podcast playback: a MediaSessionService hosting ExoPlayer, which
/// provides the media notification, lockscreen controls, and audio focus. It also
/// owns the resume book — a lightweight main-thread poll records the current
/// position into <see cref="PlaybackProgressStore"/> so playback resumes exactly
/// even when listening happens entirely in the background. Skip-silence (an
/// ExoPlayer setting not reachable through MediaController) is toggled via an
/// Intent from the activity.
///
/// Also hosts a second, independent <see cref="MediaLibrarySession"/> for the streaming
/// service's songs, wrapping <see cref="StreamSessionPlayer"/> instead of ExoPlayer — see
/// the design note above <see cref="DriveSessionId"/>. <c>MediaLibraryService</c>'s
/// covariant <c>OnGetSession</c> override requires returning a
/// <c>MediaLibrarySession</c> specifically (not a plain <c>MediaSession</c>), which is
/// why the streaming side is a second <c>MediaLibrarySession</c> too rather than a lighter
/// plain session — this single service can only ever hand back that one type.
/// </summary>
[Service(
    Name = "com.storyworthtelling.focusphone.audio.PlaybackService",
    Exported = true,
    ForegroundServiceType = ForegroundService.TypeMediaPlayback)]
[IntentFilter(["androidx.media3.session.MediaLibraryService"])]
public partial class PlaybackService : MediaLibraryService, IWavePlayer, ICarPlayer
{
    private const long RecordIntervalMs = 10_000;

    /// <summary>The connection-hint value (see <see cref="ConnectionHintSessionKey"/>) and
    /// <see cref="AudioPlaybackCommands.ExtraSessionId"/> value naming the Drive/podcast session.</summary>
    public const string DriveSessionId = "drive";

    /// <summary>The connection-hint value and <see cref="AudioPlaybackCommands.ExtraSessionId"/>
    /// value naming the streaming session.</summary>
    public const string StreamSessionId = "stream";

    /// <summary>
    /// The <c>MediaController.Builder.SetConnectionHints</c> key <see cref="ScorePlayback"/> sets
    /// to <see cref="DriveSessionId"/> or <see cref="StreamSessionId"/> to reach a specific one of
    /// this service's two sessions — an ordinary <c>SessionToken(context, componentName)</c> only
    /// names the service, not which of several sessions inside it a controller wants, so
    /// <see cref="OnGetSession"/> reads this out of <c>ControllerInfo.ConnectionHints</c> instead.
    /// A controller that connects without this hint at all — the lockscreen, Bluetooth, Android
    /// Auto, none of which know this service hosts two sessions — falls back to
    /// <see cref="activeSessionId"/>, so whichever source is actually playing is what those
    /// surfaces see.
    /// </summary>
    private const string ConnectionHintSessionKey = "score.session";

    private MediaLibrarySession? driveMediaSession;
    private MediaLibrarySession? streamMediaSession;
    private Task? streamBuild;
    private IExoPlayer? player;
    private PlaybackProgressStore? progressStore;
    private PlaybackProgressBook book = new();
    private Handler? handler;
    private Java.Lang.Runnable? recorder;
    private EqualizerStore? equalizerStore;
    private readonly AudioEffects audioEffects = new();
    private DeviceAudioWatch? deviceAudio;
    private Android.Media.AudioManager? audio;

    // Each track's ReplayGain, for sound check (W7.3). Read with the catalog; refreshed when effects are re-applied.
    private IReadOnlyDictionary<string, double?> replayGains = new Dictionary<string, double?>();

    // The library's tracks by media id, for the crossfade's rule (board 7); read with the catalog.
    private IReadOnlyDictionary<string, Track> tracks = new Dictionary<string, Track>();
    private Crossfader? crossfader;

    // The files' player in a queue they share with streamed songs, and its own crossfade between two of them.
    private FilePlayer? mixedFiles;
    private Crossfader? mixedFader;
    private DefaultMediaSourceFactory? sources;
    private IDataSourceFactory? readFactory;

    // The volume sound check set for the song playing, before the crossfade's own fade on top of it.
    private float loudnessVolume = 1f;

    // Which session OnGetSession hands back to a controller that connects without naming one —
    // see ConnectionHintSessionKey. Defaults to Drive: until something has actually started streaming
    // playback, the lockscreen/Bluetooth/Auto should see the session that might have something in
    // it, not the one that provably doesn't yet.
    private string activeSessionId = DriveSessionId;

    public override void OnCreate()
    {
        base.OnCreate();
        progressStore = new PlaybackProgressStore(this);
        book = new PlaybackProgressBook(progressStore.Load());

        // Drive-backed music (drive://{fileId}) resolves to an authed download URL per
        // open; podcast http(s) URIs pass through. One factory serves both sides.
        var resolvingFactory = new ResolvingDataSource.Factory(
            PodcastAudioSource.Factory(),
            new DriveMediaResolver(new DeviceAccountTokenProvider()));

        // Read through the download cache: anything downloaded plays from disk and
        // needs no network, and everything else streams exactly as before. It is
        // read-only, so streaming a track can never quietly fill the download budget
        // with something nobody asked to keep.
        readFactory = Downloads.ReadFactory(this, resolvingFactory);
        // Hand audio focus to ExoPlayer so playback ducks/pauses for a call or nav prompt and resumes after,
        // and pauses when headphones unplug (Phase 8 — none of this was configured before).
        var audioAttributes = new AudioAttributes.Builder()
            .SetUsage(C.UsageMedia)!
            .SetContentType(C.AudioContentTypeMusic)!
            .Build()!;
        sources = new DefaultMediaSourceFactory(readFactory);
        player = new ExoPlayerBuilder(this)
            .SetMediaSourceFactory(sources)
            .SetAudioAttributes(audioAttributes, true)
            .SetHandleAudioBecomingNoisy(true)
            .Build()!;
        // A Drive 401, a codec failure or a dead podcast redirect used to leave no trace at all (audit 08 §13).
        player.AddListener(new PlayerErrorListener(player));
        player.AddListener(new CarWatch());
        var catalog = LoadCatalog();
        replayGains = GainsOf(catalog);
        tracks = TracksOf(catalog);
        driveMediaSession = new MediaLibrarySession.Builder(this, player, new HeadsetCallback())
            .SetId(DriveSessionId)!
            .Build();

        equalizerStore = new EqualizerStore(this);
        ApplyAudioEffects();

        handler = new Handler(Looper.MainLooper!);
        crossfader = new Crossfader(this, player, sources, FadeSideOf, ApplyVolume, handler);
        recorder = new Java.Lang.Runnable(RecordTick);
        audio = (Android.Media.AudioManager)GetSystemService(AudioService)!;

        // Wave on the watch reaches the player through the listener (P14 C2), on this service's own thread.
        ScorePlayers.Attach(this, handler);
        CarLink.Attach(this);
        Speakers.Attach(this);
        deviceAudio = new DeviceAudioWatch(this, equalizerStore, ApplyAudioEffects);
        deviceAudio.Start(handler);
        handler.PostDelayed(recorder, RecordIntervalMs);

        // Best-effort, off the main thread, matching MusicLibrary.RestoreFolderFromVault: with nobody signed in this
        // quietly leaves streamMediaSession null, and the owner's files and podcasts play as they always did.
        StreamingService.Changed += ChangeStream;
        EnsureStreamSession();
    }

    // Settings switched the service: the old one's player goes, and the next streaming start builds the new one's.
    private void ChangeStream()
    {
        activeSessionId = DriveSessionId;
        ReleaseStream();
    }

    private void ReleaseStream()
    {
        mixedFader?.Stop();
        mixedFader = null;
        mixedFiles = null;
        streamMediaSession?.Player?.Release();
        streamMediaSession?.Release();
        streamMediaSession = null;
    }

    // On the main player's audio session, so the one equalizer is on both.
    private StreamSessionPlayer Mix(IStreamEngine stream)
    {
        var mixed = new ExoPlayerBuilder(this)
            .SetMediaSourceFactory(sources!)
            .SetHandleAudioBecomingNoisy(true)
            .Build()!;
        mixed.AudioSessionId = player!.AudioSessionId;
        mixedFiles = new FilePlayer(mixed, ApplyAudioEffects);
        mixedFiles.HoldFocus(true);
        mixedFader = new Crossfader(this, mixed, sources!, FadeSideOf, ApplyVolume, handler!);
        var engine = new MixedEngine(stream, mixedFiles, new QueueClock(this), OnMain, line => HeadLog.Info("MixedQueue", line)); // not copy: a log source
        return new StreamSessionPlayer(Looper.MainLooper!, engine, items => mixedFiles.Queue = items);
    }

    private void OnMain(Action act)
    {
        if (Looper.MyLooper() == Looper.MainLooper)
        {
            act();
        }
        else
        {
            handler?.Post(act);
        }
    }

    // Whose sound the equalizer, sound check and the crossfade are for.
    private (IExoPlayer? Player, Crossfader? Fader, float Gain) Sounding() =>
        activeSessionId == StreamSessionId && mixedFiles is { } files
            ? (files.Player, mixedFader, files.Gain)
            : (player, crossfader, 1f);

    /// <summary>
    /// Starts building the streaming session unless it exists or a build is already running. Called
    /// at creation and again whenever Score asks for the streaming session before it exists — the
    /// first build can fail for a reason that has since cleared (no network at the moment the
    /// service started, or no sign-in yet: signing in does not restart this service).
    /// Main thread only, like everything else that touches the session fields.
    /// </summary>
    private void EnsureStreamSession()
    {
        // A Player that failed to construct fails the same way again in this process (and used to leak
        // its cache's folder lock doing it), so it is not asked for twice.
        if (streamMediaSession is not null || streamBuild is { IsCompleted: false }
            || !StreamingService.Current.CanPlay)
        {
            return;
        }

        streamBuild = Task.Run(() => BuildStreamSessionAsync());
    }

    /// <summary>
    /// Builds the second session, if somebody is signed in to the streaming service. Every step degrades quietly (log and
    /// return) rather than throwing, the same rule every other vault-backed feature in this app follows: a missing account,
    /// an unreachable vault or a refused token are all "not signed in today", not errors.
    /// </summary>
    private async Task BuildStreamSessionAsync()
    {
        const string logTag = "PlaybackService.Stream";
        try
        {
            var service = StreamingService.Current;
            if (!service.IsSignedIn(this))
            {
                Android.Util.Log.Debug(logTag, "Nobody is signed in; skipping the streaming session.");
                return;
            }

            if (await service.PrepareAsync(Application!, CancellationToken.None) is not { } build)
            {
                return; // the service has said why
            }

            // Session/player construction has to happen on the application looper's thread — everything
            // else in this service already runs on the main thread by Service-lifecycle default, so this
            // is the one place that has to hop back to it explicitly, having done the async vault/network
            // work off it.
            var ready = new TaskCompletionSource();
            handler?.Post(() =>
            {
                try
                {
                    if (service != StreamingService.Current)
                    {
                        return; // switched while this was building
                    }

                    var sessionPlayer = Mix(build());
                    sessionPlayer.AddListener(new CarWatch());
                    streamMediaSession = new MediaLibrarySession.Builder(this, sessionPlayer, new HeadsetCallback())
                        .SetId(StreamSessionId)!
                        .Build();
                    Android.Util.Log.Debug(logTag, "Streaming session built.");
                }
                catch (Exception e)
                {
                    AudioDiagnostics.LogWarning(logTag, $"Building the streaming session threw: {e}");
                }
                finally
                {
                    ready.SetResult();
                }
            });
            await ready.Task;
        }
        catch (Exception e)
        {
            // Nothing awaits this task, so a throw here (the token refresh offline, its host not resolving)
            // went unobserved and was recorded as a crash. One line instead; the task then completes, which
            // is what leaves EnsureStreamSession free to build again the next time Score asks for the session
            // (clearing the field from here could race a build already started after it).
            HeadLog.Warn(logTag, "Streaming session not built: "
                + Storyworthtelling.Diagnostics.PlainError.Describe(e, StreamingService.Current.Name));
        }
    }

    // Bind the saved equalizer curve + loudness boost to the player's current audio session. Cheap to call
    // repeatedly — AudioEffects only re-attaches when the session id actually changes.
    private void ApplyAudioEffects()
    {
        var (sounding, fading, _) = Sounding();
        if (player is null || sounding is null || equalizerStore is null)
        {
            return;
        }

        var settings = equalizerStore.LoadLibrary()?.Active ?? new EqualizerSettings(false, []);
        var mediaId = sounding.CurrentMediaItem?.MediaId;
        var gain = mediaId is not null && replayGains.TryGetValue(mediaId, out var known) ? known : null;
        var loudness = SoundCheck.Plan(gain, equalizerStore.SoundCheck, equalizerStore.LoudnessMillibels);
        audioEffects.Apply(player.AudioSessionId, settings, loudness.BoostMillibels);
        // A cut is the player's own volume: Android's loudness enhancer only raises (sound check, W7.3).
        loudnessVolume = loudness.Volume;
        if (fading is { IsFading: false } fader)
        {
            fader.TailVolume = loudness.Volume;
        }
        ApplyVolume();
    }

    // Sound check's volume with the crossfade's fade on top (board 7): the fade runs many times a second, so it
    // sets only the volume rather than reading the equalizer again.
    private void ApplyVolume()
    {
        var (sounding, fading, gain) = Sounding();
        if (sounding is not null)
        {
            sounding.Volume = loudnessVolume * gain * (fading?.MainGain ?? 1f);
        }
    }

    // What the crossfade's rule knows of an item: a library track, an episode (it carries its feed), or neither.
    private FadeSide FadeSideOf(MediaItem item)
    {
        if (item.MediaId is { } id && tracks.TryGetValue(id, out var track))
        {
            return FadeSide.Of(track);
        }
        return item.MediaMetadata?.Extras?.ContainsKey(PodcastsArea.FeedIdExtraKey) == true
            ? FadeSide.Episode(TimeSpan.Zero)
            : FadeSide.Unknown;
    }

    private static IReadOnlyDictionary<string, Track> TracksOf(MusicCatalog catalog) =>
        catalog.Songs().GroupBy(track => track.Id).ToDictionary(group => group.Key, group => group.First());

    private static IReadOnlyDictionary<string, double?> GainsOf(MusicCatalog catalog) =>
        catalog.Songs().Where(track => track.ReplayGainDb is not null)
            .GroupBy(track => track.Id)
            .ToDictionary(group => group.Key, group => group.First().ReplayGainDb);

    // Covariant return (MediaLibrarySession, not MediaSession): Java's
    // MediaLibraryService.onGetSession returns MediaLibrarySession, so the generated
    // wrapper must too, or javac rejects it.
    public override MediaLibrarySession? OnGetSession(MediaSession.ControllerInfo? controllerInfo) =>
        ResolveSession(controllerInfo);

    // The one Java calls. The misspelling is the Media3 1.5 binding's own (put right in later ones), and the return type
    // must be exactly its: a covariant override is left out of the generated Java class, which then won't compile.
    public override MediaSession? OnGetSeesionFromMediaLibraryService(MediaSession.ControllerInfo? controllerInfo) =>
        ResolveSession(controllerInfo);

    // See ConnectionHintSessionKey: a controller that didn't ask gets whichever source is actually
    // active (Drive while the streaming session is not built yet).
    //
    // A controller that asked for the streaming session is refused (null) until it exists,
    // and its asking starts a build. It used to be handed the Drive session instead, which is how
    // Play on a Discover pick "opened the bar but never played": Score connects both controllers
    // the moment it opens, the streaming session takes the network to build, so on a cold
    // start Score's streaming controller was bound to the Drive ExoPlayer for the rest of the run —
    // and ExoPlayer cannot play a streamed song's id, so the bar showed the track's name and nothing
    // played. Refused, ScorePlayback knows it has no streaming session and connects again on Play.
    private MediaLibrarySession? ResolveSession(MediaSession.ControllerInfo? controllerInfo)
    {
        var hint = controllerInfo?.ConnectionHints?.GetString(ConnectionHintSessionKey);
        if (hint == StreamSessionId)
        {
            if (streamMediaSession is null)
            {
                EnsureStreamSession();
            }

            return streamMediaSession;
        }

        return (hint ?? activeSessionId) switch
        {
            StreamSessionId => streamMediaSession ?? driveMediaSession,
            _ => driveMediaSession,
        };
    }

    private MusicCatalog LoadCatalog()
    {
        using var database = MusicDatabase.Open(this);
        return new MusicCatalog(database.Catalog.LoadAll());
    }

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == AudioPlaybackCommands.ActionSetSkipSilence && player is not null)
        {
            player.SkipSilenceEnabled = intent.GetBooleanExtra(AudioPlaybackCommands.ExtraEnabled, false);
            return StartCommandResult.Sticky;
        }

        if (intent?.Action == AudioPlaybackCommands.ActionApplyAudioEffects)
        {
            // The equalizer screen may have turned sound check on after a rescan read new tags.
            var catalog = LoadCatalog();
            replayGains = GainsOf(catalog);
            tracks = TracksOf(catalog);
            ApplyAudioEffects();
            return StartCommandResult.Sticky;
        }

        if (intent?.Action == AudioPlaybackCommands.ActionSetActiveSession)
        {
            var sessionId = intent.GetStringExtra(AudioPlaybackCommands.ExtraSessionId);
            if (sessionId is DriveSessionId or StreamSessionId)
            {
                activeSessionId = sessionId;
                ApplyAudioEffects();
                CarLink.Tell();
            }

            return StartCommandResult.Sticky;
        }

        return base.OnStartCommand(intent, flags, startId);
    }

    private void RecordTick()
    {
        RecordCurrentPosition();
        ApplyAudioEffects(); // keep effects bound as the audio session changes across tracks, and sound check per track
        deviceAudio?.Observe(); // learn what the owner set on the device that is playing
        if (handler is not null && recorder is not null)
        {
            handler.PostDelayed(recorder, RecordIntervalMs);
        }
    }

    private void RecordCurrentPosition()
    {
        // Whichever player has the queue, so one of files and streamed songs is picked back up where it was.
        var active = ActivePlayer();
        var mediaId = active?.CurrentMediaItem?.MediaId;
        if (active is null || string.IsNullOrEmpty(mediaId))
        {
            return;
        }

        var position = TimeSpan.FromMilliseconds(active.CurrentPosition);
        var duration = active.Duration > 0
            ? TimeSpan.FromMilliseconds(active.Duration)
            : (TimeSpan?)null;
        // Read back first: Playing saves the position of the queue it switches away from (the owner's switch between
        // the music and podcast queues), and this copy would otherwise write an older one over it.
        book = new PlaybackProgressBook(progressStore!.Load());
        book.Record(mediaId!, position, duration, DateTimeOffset.Now);
        progressStore.Save(book.Export());
    }

    public override void OnDestroy()
    {
        StreamingService.Changed -= ChangeStream;
        ScorePlayers.Detach(this);
        CarLink.Detach(this);
        RecordCurrentPosition();
        if (stage is not null)
        {
            stage = null;
            driveMediaSession!.Player = player!; // the speaker's own is let go with it
        }

        Speakers.Detach(this);
        if (handler is not null && recorder is not null)
        {
            handler.RemoveCallbacks(recorder);
        }

        crossfader?.Stop();
        crossfader = null;
        audioEffects.Release();
        deviceAudio?.Stop();
        deviceAudio = null;
        driveMediaSession?.Player?.Release();
        driveMediaSession?.Release();
        driveMediaSession = null;
        player = null;

        ReleaseStream();

        base.OnDestroy();
    }

    // ---- Wave on the watch (P14 C2): what the wrist asks of the player, on this service's own thread ----

    // The session external surfaces are handed: the streaming one while it is active and built, else the Drive session's.
    private IPlayer? ActivePlayer() => stage?.Player ?? (activeSessionId == StreamSessionId ? streamMediaSession?.Player ?? player : player);

    PlayerState IWavePlayer.State()
    {
        var active = ActivePlayer();
        var mediaId = active?.CurrentMediaItem?.MediaId;
        var duration = active is { Duration: > 0 } ? TimeSpan.FromMilliseconds(active.Duration) : TimeSpan.Zero;
        return new PlayerState(
            string.IsNullOrEmpty(mediaId) ? null : mediaId,
            TimeSpan.FromMilliseconds(Math.Max(0, active?.CurrentPosition ?? 0)),
            duration,
            active?.IsPlaying == true,
            active?.PlaybackParameters?.Speed ?? 1.0f,
            MusicVolume());
    }

    bool IWavePlayer.Act(ActOnPlayer act)
    {
        if (act.Act == PlayerAct.Volume)
        {
            if (stage is not null)
            {
                stage.Player.SetDeviceVolume((int)Math.Round(act.Level * SpeakerStage.VolumeSteps / 100.0), 0);
                return true;
            }

            // The phone's music volume, as the wave's height on the watch draws it (A72).
            if (audio is null || audio.GetStreamMaxVolume(Android.Media.Stream.Music) is not (> 0 and var max))
            {
                return false;
            }
            audio.SetStreamVolume(Android.Media.Stream.Music, (int)Math.Round(act.Level * max / 100.0), 0);
            return true;
        }

        if (ActivePlayer() is not { CurrentMediaItem: not null } active)
        {
            return false;
        }
        switch (act.Act)
        {
            case PlayerAct.Play:
                active.Play();
                break;
            case PlayerAct.Pause or PlayerAct.HandToWrist:
                active.Pause();
                break;
            case PlayerAct.Next:
                active.SeekToNext();
                break;
            case PlayerAct.Previous:
                active.SeekToPrevious();
                break;
            case PlayerAct.Seek:
                active.SeekTo((long)act.Position.TotalMilliseconds);
                break;
        }
        return true;
    }

    // As ScorePlayback.Start does it from Score's screens: the session the first item belongs to, its speed and
    // skip-silence set on every start, the other session paused, and external surfaces handed the one now playing.
    bool IWavePlayer.Start(PhoneStart start)
    {
        if (start.Items.Count == 0)
        {
            return false;
        }

        // A speaker takes whatever is started, and steps past what it can't play.
        var streamed = stage is null && start.Items.Any(item => StreamingService.Current.Owns(item.MediaId));
        var (items, index, from) = (start.Items.ToList(), start.Index, start.From);
        if (streamed && streamMediaSession is null)
        {
            EnsureStreamSession();
            // The files play meanwhile, as they do from Score's screens.
            (items, index, var same) = ScorePlayback.FilesOnly(items, index);
            if (items.Count == 0)
            {
                return false;
            }
            from = same ? from : TimeSpan.Zero;
            streamed = false;
        }

        IPlayer? chosen = stage is not null ? stage.Player : streamed ? streamMediaSession?.Player : player;
        if (chosen is null)
        {
            return false;
        }

        chosen.SetMediaItems(items, index, (long)from.TotalMilliseconds);
        chosen.SetPlaybackSpeed(start.Speed);
        chosen.Prepare();
        if (start.Play)
        {
            chosen.Play();
        }
        else
        {
            chosen.Pause();
        }
        if (!streamed && player is not null)
        {
            player.SkipSilenceEnabled = start.SkipSilence;
            if (items.Any(item => item.MediaMetadata?.Extras?.ContainsKey(PodcastsArea.FeedIdExtraKey) == true))
            {
                player.ShuffleModeEnabled = false; // shuffle is a song run's, and would play the episodes out of turn
            }
        }

        (streamed ? player : streamMediaSession?.Player)?.Pause();
        if (stage is not null)
        {
            player?.Pause();
        }

        activeSessionId = streamed ? StreamSessionId : DriveSessionId;
        CarLink.Tell();
        return true;
    }

    // ---- The car (Android Auto): what CarService shows and asks, on this service's own thread ----

    CarNow ICarPlayer.Now()
    {
        var active = ActivePlayer();
        if (active?.CurrentMediaItem is not { MediaId: { Length: > 0 } mediaId } item)
        {
            return CarNow.Nothing;
        }

        var words = item.MediaMetadata;
        return new CarNow(
            mediaId,
            words?.Title?.ToString() ?? string.Empty,
            words?.Artist?.ToString(),
            words?.AlbumTitle?.ToString(),
            words?.Extras?.GetString(PodcastsArea.FeedIdExtraKey),
            TimeSpan.FromMilliseconds(Math.Max(0, active.CurrentPosition)),
            active.Duration > 0 ? TimeSpan.FromMilliseconds(active.Duration) : TimeSpan.Zero,
            active.IsPlaying,
            active.PlayWhenReady && active.PlaybackState == BasePlayer.InterfaceConsts.StateBuffering,
            active.PlaybackParameters?.Speed ?? 1.0f,
            // A run with streamed songs in it isn't shuffled, as on Playing's own long press.
            Shuffles: ReferenceEquals(active, player),
            active.ShuffleModeEnabled,
            active.HasNextMediaItem,
            active.PlayerError is not null);
    }

    void ICarPlayer.SavePlace() => RecordCurrentPosition();

    void ICarPlayer.SetSpeed(float speed) => ActivePlayer()?.SetPlaybackSpeed(speed);

    void ICarPlayer.SetShuffle(bool on)
    {
        if (player is not null && ReferenceEquals(ActivePlayer(), player))
        {
            player.ShuffleModeEnabled = on;
        }
    }

    void IWavePlayer.Resumed(IReadOnlyList<ResumePoint> resumes)
    {
        WaveReads.Record(book, resumes);
        progressStore?.Save(book.Export());
    }

    private int MusicVolume()
    {
        if (stage is not null)
        {
            return stage.Volume * 100 / SpeakerStage.VolumeSteps;
        }

        if (audio is null || audio.GetStreamMaxVolume(Android.Media.Stream.Music) is not (> 0 and var max))
        {
            return 0;
        }
        return (int)Math.Round(audio.GetStreamVolume(Android.Media.Stream.Music) * 100.0 / max);
    }

    // Headset gestures (W7.3). Browsing isn't answered here: Microsoft's binding of Media3 1.5 leaves out the call that
    // lists a page's children, so Android Auto is served by CarService, over the same players.
    private sealed class HeadsetCallback : Java.Lang.Object, MediaLibrarySession.ICallback
    {
        private readonly MediaButtonGesture gesture = new(MediaButtonGesture.DefaultWindow);
        private readonly Handler buttons = new(Looper.MainLooper!);

        // Headset gestures (W7.3): one press plays or pauses, two skip forward, three skip back. Only the
        // headset's own button is taken; every other media key goes to Media3 as before.
        // Explicit, so a signature that drifts from the binding fails the build instead of quietly overriding nothing.
        bool MediaSession.ICallback.OnMediaButtonEvent(MediaSession session, MediaSession.ControllerInfo controllerInfo, Intent intent)
        {
#pragma warning disable CA1422, CS0618 // the typed overload is API 33+; this runs on older phones too
            var key = intent.GetParcelableExtra(Intent.ExtraKeyEvent) as KeyEvent;
#pragma warning restore CA1422, CS0618
            if (key is null || key.KeyCode is not (Keycode.Headsethook or Keycode.MediaPlayPause))
            {
                return false;
            }

            if (key.Action == KeyEventActions.Down && key.RepeatCount == 0)
            {
                gesture.Press(DateTimeOffset.UtcNow);
                buttons.PostDelayed(() => Resolve(session.Player), (long)MediaButtonGesture.DefaultWindow.TotalMilliseconds + 50);
            }
            return true;
        }

        private void Resolve(IPlayer? player)
        {
            if (player is null)
            {
                return;
            }
            switch (gesture.Flush(DateTimeOffset.UtcNow))
            {
                case MediaButtonAction.PlayPause when player.IsPlaying:
                    player.Pause();
                    break;
                case MediaButtonAction.PlayPause:
                    player.Play();
                    break;
                case MediaButtonAction.Next:
                    player.SeekToNext();
                    break;
                case MediaButtonAction.Previous:
                    player.SeekToPrevious();
                    break;
            }
        }
    }
}

/// <summary>Writes each playback error to the head's log: the error code, the kind of source and its host, nothing else.</summary>
internal sealed class PlayerErrorListener(IPlayer player) : Java.Lang.Object, IPlayerListener
{
    public void OnPlayerError(PlaybackException? error) =>
        HeadLog.Warn("Player", PlayerErrorLine.Format(
            error?.ErrorCodeName ?? "unknown", player.CurrentMediaItem?.PlaybackProperties?.Uri?.ToString()));
}
