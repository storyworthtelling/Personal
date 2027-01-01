using Android.Content;
using Android.Media;
using Android.Media.Session;
using Android.OS;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using MediaController = Android.Media.Session.MediaController;

namespace Score;

/// <summary>
/// YouTube Music's own app as <see cref="StreamSessionPlayer"/> drives it. A song's link starts it, which brings that app to
/// the front, so Score comes back over it as soon as the song sounds. The link carries the songs after it as a list, so the
/// app goes on by itself; from there Score pauses, skips and follows it through the media controls any headset uses
/// (<see cref="YouTubeMusicRun"/> decides what each look at them means).
///
/// <para>Opening an app from behind, and coming back, both need Android's "display over other apps".</para>
/// </summary>
internal sealed class YouTubeMusicEngine : IStreamEngine
{
    private const string LogTag = "YouTubeMusic"; // not copy: a log source
    private const long SoundingLookMs = 1_000;
    private const long QuietLookMs = 5_000;

    // The list is worth a moment's wait and no more: without it the song still plays.
    private static readonly TimeSpan ListPatience = TimeSpan.FromSeconds(4);

    // Score is back a little before its own patience runs out, so its notice is seen.
    private static readonly TimeSpan BackBefore = TimeSpan.FromSeconds(3);

    private readonly Context context;
    private readonly Handler handler = new(Looper.MainLooper!);
    private readonly PlaybackWish wish = new();
    private readonly YouTubeMusicRun run = new();
    private readonly Heard heard;
    private IReadOnlyList<StreamSong> queued = [];
    private MediaController? controller;
    private int load;
    private int asked = -1;
    private bool givenUp;
    private int opening = -1;
    private DateTimeOffset? bringingSince;
    private TimeSpan openingTakes = TimeSpan.FromSeconds(4); // until it has been seen
    private double? seekTo;
    private DateTimeOffset? inFrontSince;
    private double position;
    private DateTimeOffset positionAt;

    public YouTubeMusicEngine(Context context)
    {
        this.context = context;
        heard = new Heard(this);
    }

    public event Action<string?>? TrackEnded;

    public event Action<StreamFailure, string?>? PlaybackError;

    public event Action? StateChanged;

    public event Action<bool>? PlayingChanged;

    public event Action<int>? Moved;

    public event Action? BroughtUp;

    public string Service => YouTubeMusicStreaming.ServiceName;

    // The list, then another app coming up from nothing.
    public TimeSpan Patience => StreamStartWatch.Patience * 2;

    public StreamEngineState State { get; private set; } = StreamEngineState.Paused;

    public string? StateName { get; private set; }

    public double PositionSeconds
    {
        get
        {
            var at = position + (State == StreamEngineState.Playing ? (DateTimeOffset.UtcNow - positionAt).TotalSeconds : 0);
            return DurationSeconds is { } length ? Math.Min(at, length) : at;
        }
    }

    public double? DurationSeconds { get; private set; }

    public StreamPreview? Preview => null;

    public void Queue(IReadOnlyList<StreamSong> songs, int current)
    {
        if (!ReferenceEquals(queued, songs))
        {
            queued = songs;
            run.Queue(songs);
        }

        run.Want(current);
    }

    public void Edit(IReadOnlyList<StreamSong> songs, PlaceShift shift)
    {
        queued = songs;
        run.Edit(songs, shift);
    }

    // The song's link, let sound for the moment it takes to be sure of it, and then it waits at its start.
    public bool BringUp(IReadOnlyList<StreamSong> songs, int place)
    {
        if (!YouTubeMusicAccess.Setup(context).IsReady)
        {
            return false;
        }

        Queue(songs, place);
        Load(songs[place].Id);
        bringingSince = DateTimeOffset.UtcNow;
        Play();
        return true;
    }

    // Its play button is quick; its link has to bring the app up first, and that is as long as it last took.
    public TimeSpan NeedsToStart(int place) => run.StepTo(place) == AppStep.Open ? openingTakes : TimeSpan.FromSeconds(0.8);

    public void Load(string songId)
    {
        bringingSince = null;
        load++;
        givenUp = false;
        seekTo = null;
        DurationSeconds = null;
        wish.Load();
        Be(StreamEngineState.Paused, 0);
    }

    public void Play()
    {
        wish.Ask(play: true, DateTimeOffset.UtcNow);
        if (asked == load && (run.Started || !givenUp))
        {
            // On its way: telling the app to play now would sound the song before.
            if (run.Started)
            {
                controller?.GetTransportControls()?.Play();
            }
        }
        else
        {
            asked = load;
            givenUp = false;
            Bring();
        }

        LookIn(SoundingLookMs);
    }

    public void Pause()
    {
        wish.Ask(play: false, DateTimeOffset.UtcNow);
        givenUp = !run.Started;
        if (asked >= 0)
        {
            controller?.GetTransportControls()?.Pause();
        }
    }

    public void Seek(double seconds)
    {
        run.Sought();
        if (run.Started)
        {
            controller?.GetTransportControls()?.SeekTo((long)(seconds * 1000));
        }
        else
        {
            seekTo = seconds;
        }

        position = seconds;
        positionAt = DateTimeOffset.UtcNow;
    }

    public void Release()
    {
        Pause();
        handler.RemoveCallbacksAndMessages(null);
        LetGo();
    }

    private void Bring()
    {
        Be(StreamEngineState.Loading, 0);
        if (!YouTubeMusicAccess.Setup(context).IsReady)
        {
            Fail(StreamFailure.NotSignedIn, "SETUP"); // not copy: a log word
            return;
        }

        Find();
        if (controller?.GetTransportControls() is { } controls)
        {
            switch (run.Next(DateTimeOffset.UtcNow))
            {
                case AppStep.SkipNext:
                    controls.SkipToNext();
                    return;
                case AppStep.Resume:
                    controls.Play();
                    return;
                case AppStep.Restart:
                    controls.SeekTo(0);
                    controls.Play();
                    return;
            }
        }

        // Quiet while the next song is on its way, so the old one isn't taken for it.
        controller?.GetTransportControls()?.Pause();
        _ = OpenAsync(load);
    }

    private async Task OpenAsync(int forLoad)
    {
        opening = forLoad;
        try
        {
            var songs = run.ToHand();
            if (songs.Count == 0)
            {
                Fail(StreamFailure.Unexpected, "NOT_ITS_SONG"); // not copy: a log word
                return;
            }

            string? list = null;
            if (songs.Count > 1)
            {
                using var patience = new CancellationTokenSource(ListPatience);
                (list, var why) = await YouTubeMusicCatalogClient.ListOfAsync(
                    HeadHttp.Shared, [.. songs.Select(song => song.Id)], patience.Token);
                if (list is null)
                {
                    HeadLog.Warn(LogTag, YouTubeMusicLines.NoList(why));
                }
            }

            if (forLoad != load || !wish.Playing)
            {
                if (forLoad == load)
                {
                    asked = -1; // paused while it waited: Play opens it
                    Be(StreamEngineState.Paused, 0);
                }

                return;
            }

            var count = list is null ? 1 : songs.Count;
            Find();
            run.Opened(count, DateTimeOffset.UtcNow, Read(controller?.PlaybackState)?.Title);
            context.StartActivity(new Intent(Intent.ActionView, Android.Net.Uri.Parse(YouTubeMusicLinks.Watch(songs[0].Id, list)))
                .SetPackage(YouTubeMusicAccess.Package)!
                .AddFlags(ActivityFlags.NewTask | ActivityFlags.NoAnimation));
            inFrontSince = DateTimeOffset.UtcNow;
            HeadLog.Info(LogTag, YouTubeMusicLines.Opened(count));
        }
        catch (Exception e) when (e is ActivityNotFoundException or Java.Lang.Exception)
        {
            HeadLog.Quiet(LogTag, "YOUTUBE MUSIC not opened", e); // not copy: a log line
            Fail(StreamFailure.NotSignedIn, "NOT_OPENED"); // not copy: a log word
        }
        finally
        {
            opening = opening == forLoad ? -1 : opening;
        }
    }

    private void LookIn(long wait)
    {
        handler.RemoveCallbacksAndMessages(null);
        handler.PostDelayed(Look, wait);
    }

    private void Look()
    {
        if (asked < 0)
        {
            return;
        }

        // The link isn't sent yet, so whatever the app shows is from before.
        if (opening == load)
        {
            LookIn(SoundingLookMs);
            return;
        }

        Find();
        var now = DateTimeOffset.UtcNow;
        var state = controller?.PlaybackState;
        var reading = Read(state);
        var word = run.Observe(reading, wish.Playing, now);
        if (word is not (AppWord.Nothing or AppWord.Nudge or AppWord.Between))
        {
            HeadLog.Info(LogTag, YouTubeMusicLines.Heard(word));
        }

        switch (word)
        {
            case AppWord.Started:
                Begin();
                if (asked < 0)
                {
                    return; // it only had to be brought up
                }

                break;
            case AppWord.Nudge:
                controller?.GetTransportControls()?.Play();
                break;
            case AppWord.Moved:
                DurationSeconds = null;
                Moved?.Invoke(run.Wanted);
                break;
            case AppWord.Reopen:
                _ = OpenAsync(load);
                break;
            case AppWord.Overran:
                controller?.GetTransportControls()?.Pause();
                controller?.GetTransportControls()?.SeekTo(0);
                End();
                return;
            case AppWord.Strayed:
                controller?.GetTransportControls()?.Pause();
                End();
                return;
            case AppWord.Finished:
                End();
                return;
            case AppWord.TakenOver:
                // Their own music plays on. Play here brings Score's song back where it was.
                asked = -1;
                seekTo = PositionSeconds;
                wish.Ask(play: false, now);
                Be(StreamEngineState.Paused, PositionSeconds);
                PlayingChanged?.Invoke(false);
                return;
        }

        if (run.Started && reading is not null && word != AppWord.Between)
        {
            DurationSeconds = reading.LengthSeconds ?? DurationSeconds;
            Be(StateOf(state), reading.PositionSeconds);
            if (wish.Observe(State, now) is { } playing)
            {
                PlayingChanged?.Invoke(playing);
            }
        }
        else if (inFrontSince is { } since && now - since >= Patience - BackBefore)
        {
            ComeBack();
        }

        if (bringingSince is { } from && now - from >= Patience - BackBefore)
        {
            DoneBringing();
            return;
        }

        var wait = wish.Playing || !run.Started ? SoundingLookMs : QuietLookMs;
        if (wish.Playing && reading is not null && run.UntilItStops(reading) is { } left)
        {
            if (left <= TimeSpan.Zero)
            {
                HeadLog.Info(LogTag, "YOUTUBE MUSIC stopped at the end of its song"); // not copy: a log line
                controller?.GetTransportControls()?.Pause();
                run.Stopped();
                End();
                return;
            }

            wait = Math.Min(wait, Math.Max(20, (long)left.TotalMilliseconds));
        }

        if (asked >= 0)
        {
            LookIn(wait);
        }
    }

    // Quiet again, whether the song came or not. One that didn't is opened when its turn comes.
    private void DoneBringing()
    {
        bringingSince = null;
        asked = -1;
        wish.Ask(play: false, DateTimeOffset.UtcNow);
        controller?.GetTransportControls()?.Pause();
        Be(StreamEngineState.Paused, 0);
        ComeBack();
        BroughtUp?.Invoke();
    }

    private void Begin()
    {
        if (inFrontSince is { } since)
        {
            var took = DateTimeOffset.UtcNow - since;
            openingTakes = TimeSpan.FromSeconds(Math.Clamp(took.TotalSeconds, 2, 8));
        }

        if (bringingSince is not null)
        {
            HeadLog.Info(LogTag, "YOUTUBE MUSIC waits for its turn"); // not copy: a log line
            DoneBringing();
            controller?.GetTransportControls()?.SeekTo(0);
            run.Waits();
            return;
        }

        ComeBack();
        if (seekTo is { } seconds)
        {
            seekTo = null;
            controller?.GetTransportControls()?.SeekTo((long)(seconds * 1000));
        }

        if (!wish.Playing)
        {
            controller?.GetTransportControls()?.Pause(); // paused while it was on its way
        }
    }

    // The next song's Load and Play follow from here when there is one.
    private void End()
    {
        asked = -1;
        Be(StreamEngineState.Paused, PositionSeconds);
        TrackEnded?.Invoke(null);
    }

    private void Fail(StreamFailure failure, string code)
    {
        asked = -1;
        wish.Ask(play: false, DateTimeOffset.UtcNow);
        ComeBack();
        PlaybackError?.Invoke(failure, code);
    }

    private void ComeBack()
    {
        if (inFrontSince is null)
        {
            return;
        }

        inFrontSince = null;
        try
        {
            // As a tap on Score's own icon does it, so whichever of its screens was up is up again.
            context.StartActivity(context.PackageManager!.GetLaunchIntentForPackage(context.PackageName!)!
                .AddFlags(ActivityFlags.NoAnimation));
        }
        catch (Java.Lang.Exception e)
        {
            HeadLog.Quiet(LogTag, "YOUTUBE MUSIC Score didn’t come back", e); // not copy: a log line
        }
    }

    private void Be(StreamEngineState state, double at)
    {
        var changed = state != State;
        State = state;
        position = at;
        positionAt = DateTimeOffset.UtcNow;
        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    private StreamEngineState StateOf(PlaybackState? state)
    {
        StateName = state?.State.ToString();
        return state?.State switch
        {
            PlaybackStateCode.Playing => StreamEngineState.Playing,
            PlaybackStateCode.Paused or PlaybackStateCode.Stopped => StreamEngineState.Paused,
            _ => StreamEngineState.Loading,
        };
    }

    private AppReading? Read(PlaybackState? state)
    {
        if (state is null || controller is null)
        {
            return null;
        }

        var playing = state.State == PlaybackStateCode.Playing;
        // The position is as of the app's last word, so it is carried forward to now.
        var at = state.Position + (playing ? (long)((SystemClock.ElapsedRealtime() - state.LastPositionUpdateTime) * state.PlaybackSpeed) : 0);
        using var about = controller.Metadata;
        var length = about?.GetLong(MediaMetadata.MetadataKeyDuration) ?? 0;
        return new(about?.GetString(MediaMetadata.MetadataKeyTitle) ?? about?.GetString(MediaMetadata.MetadataKeyDisplayTitle),
            playing, at / 1000d, length > 0 ? length / 1000d : null,
            state.State is PlaybackStateCode.Buffering or PlaybackStateCode.Connecting);
    }

    // The app makes itself a new session when it starts again, so the one in hand is checked each time.
    private void Find()
    {
        try
        {
            var manager = (MediaSessionManager)context.GetSystemService(Context.MediaSessionService)!;
            var found = manager.GetActiveSessions(YouTubeMusicAccess.Listener(context))
                .FirstOrDefault(session => session.PackageName == YouTubeMusicAccess.Package);
            if (found is not null && controller is not null && found.SessionToken!.Equals(controller.SessionToken))
            {
                return;
            }

            LetGo();
            controller = found;
            controller?.RegisterCallback(heard, handler);
        }
        catch (Java.Lang.SecurityException)
        {
            LetGo(); // notification access was taken away
        }
    }

    private void LetGo()
    {
        controller?.UnregisterCallback(heard);
        controller = null;
    }

    /// <summary>A tap on the lock screen or a headset shows here at once rather than at the next look.</summary>
    private sealed class Heard(YouTubeMusicEngine engine) : MediaController.Callback
    {
        public override void OnPlaybackStateChanged(PlaybackState? state) => Soon();

        public override void OnMetadataChanged(MediaMetadata? metadata) => Soon();

        private void Soon()
        {
            if (engine.asked >= 0)
            {
                engine.LookIn(150);
            }
        }
    }
}
