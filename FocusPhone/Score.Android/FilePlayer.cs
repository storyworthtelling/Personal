using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using Codex.Domain.Music;

namespace Score;

/// <summary>
/// The owner's own files in a queue they share with streamed songs: a run of them, played one into the next without a gap.
/// It has no media session, since <see cref="StreamSessionPlayer"/> is the whole queue's. Main thread only.
/// </summary>
internal sealed class FilePlayer : Java.Lang.Object, IPlayerListener, IFileRun
{
    private const int FadeSteps = 12;
    private const long FadeStepMs = 50;

    private static readonly AudioAttributes Attributes = new AudioAttributes.Builder()
        .SetUsage(C.UsageMedia)!
        .SetContentType(C.AudioContentTypeMusic)!
        .Build()!;

    private readonly Action soundChanged;
    private readonly Handler fades = new(Looper.MainLooper!);
    private IReadOnlyList<int> places = [];
    private bool untouched;
    private bool givingWay;

    /// <param name="soundChanged">Another song, or another <see cref="Gain"/>: sound check and the equalizer are set again.</param>
    public FilePlayer(IExoPlayer player, Action soundChanged)
    {
        Player = player;
        this.soundChanged = soundChanged;
        player.AddListener(this);
        player.AddListener(new PlayerErrorListener(player));
    }

    public event Action<int>? Moved;

    public event Action? Ended;

    public event Action? Failed;

    public event Action? StateChanged;

    public event Action? TakenAway;

    public IExoPlayer Player { get; }

    /// <summary>The whole queue, streamed songs included, that the places are places in.</summary>
    public IReadOnlyList<MediaItem> Queue { get; set; } = [];

    /// <summary>What the player's volume is multiplied by: below one while a song gives way to a streamed one.</summary>
    public float Gain { get; private set; } = 1f;

    public StreamEngineState State =>
        Player.IsPlaying ? StreamEngineState.Playing
        : Player.PlaybackState == BasePlayer.InterfaceConsts.StateBuffering ? StreamEngineState.Loading
        : StreamEngineState.Paused;

    public double PositionSeconds => Math.Max(0, Player.CurrentPosition) / 1000d;

    public double? DurationSeconds => Player.Duration > 0 ? Player.Duration / 1000d : null;

    public bool HasSong => places.Count > 0;

    public bool OnLast => Player.CurrentMediaItemIndex == places.Count - 1;

    public void Load(IReadOnlyList<int> at)
    {
        if (untouched && places.SequenceEqual(at))
        {
            return;
        }

        // A skip within the run is a seek, so what is buffered stays.
        if (at.Count > 0 && Player.PlayerError is null && places.ToList().IndexOf(at[0]) is var index and >= 0)
        {
            EndFade();
            Player.SeekTo(index, 0L);
            Player.Prepare();
            return;
        }

        Player.Pause(); // before the focus is held again, or a song fading out would take it from the one that began
        EndFade();
        places = at;
        untouched = true;
        Player.SetMediaItems([.. at.Select(place => Queue[place])], 0, 0L);
        Player.Prepare();
    }

    public void Play()
    {
        untouched = false;
        EndFade();
        Player.Play();
    }

    public void Pause() => Player.Pause();

    public void Seek(double seconds)
    {
        untouched = false;
        Player.SeekTo((long)(seconds * 1000));
    }

    public void Stop()
    {
        Player.Pause();
        EndFade();
        places = []; // first: an emptied player says it has ended
        untouched = false;
        Player.ClearMediaItems();
    }

    public void Follow(int place, IReadOnlyList<int> after)
    {
        var index = Player.CurrentMediaItemIndex;
        if (Player.MediaItemCount > index + 1)
        {
            Player.RemoveMediaItems(index + 1, Player.MediaItemCount);
        }

        if (index > 0)
        {
            Player.RemoveMediaItems(0, index);
        }

        places = [place, .. after];
        if (after.Count > 0)
        {
            Player.AddMediaItems([.. after.Select(at => Queue[at])]);
        }
    }

    public void Release()
    {
        Stop();
        Player.Release();
    }

    public void HoldFocus(bool hold) => Player.SetAudioAttributes(Attributes, hold);

    public void GiveWay()
    {
        givingWay = true;
        Fade(1);
    }

    private void Fade(int step)
    {
        if (step > FadeSteps || !Player.PlayWhenReady)
        {
            Stop();
            return;
        }

        SetGain(1f - (step / (float)FadeSteps));
        fades.PostDelayed(() => Fade(step + 1), FadeStepMs);
    }

    private void EndFade()
    {
        fades.RemoveCallbacksAndMessages(null);
        if (givingWay)
        {
            givingWay = false;
            HoldFocus(true);
        }

        SetGain(1f);
    }

    private void SetGain(float gain)
    {
        if (Gain != gain)
        {
            Gain = gain;
            soundChanged();
        }
    }

    public void OnIsPlayingChanged(bool isPlaying) => StateChanged?.Invoke();

    public void OnPlayWhenReadyChanged(bool playWhenReady, int reason)
    {
        if (!playWhenReady && reason is BasePlayer.InterfaceConsts.PlayWhenReadyChangeReasonAudioFocusLoss
            or BasePlayer.InterfaceConsts.PlayWhenReadyChangeReasonAudioBecomingNoisy)
        {
            TakenAway?.Invoke();
        }
    }

    public void OnMediaItemTransition(MediaItem? mediaItem, int reason)
    {
        soundChanged();
        // The crossfade moves on by a seek of its own, so what counts is the place, not how it was reached.
        if (mediaItem is not null && Player.PlayWhenReady && Player.CurrentMediaItemIndex is var index && index < places.Count)
        {
            Moved?.Invoke(places[index]);
        }
    }

    public void OnPlaybackStateChanged(int playbackState)
    {
        StateChanged?.Invoke();
        if (playbackState == BasePlayer.InterfaceConsts.StateEnded && places.Count > 0)
        {
            Ended?.Invoke();
        }
    }

    public void OnPlayerError(PlaybackException? error) => Failed?.Invoke();
}

/// <summary>
/// Looks at a shared queue on the main thread. Its seams are timed in this process, which the phone would otherwise let sleep
/// while another app makes the sound.
/// </summary>
internal sealed class QueueClock : IQueueClock
{
    private const long AwakeForMs = 60_000;

    private readonly Handler handler = new(Looper.MainLooper!);
    private readonly PowerManager.WakeLock awake;

    public QueueClock(Android.Content.Context context)
    {
        awake = ((PowerManager)context.GetSystemService(Android.Content.Context.PowerService)!)
            .NewWakeLock(WakeLockFlags.Partial, "score:queue")!;
        awake.SetReferenceCounted(false);
    }

    public void In(TimeSpan wait, Action look)
    {
        handler.RemoveCallbacksAndMessages(null);
        awake.Acquire(AwakeForMs); // ends by itself, should the looks ever stop
        handler.PostDelayed(look, (long)wait.TotalMilliseconds);
    }

    public void Stop()
    {
        handler.RemoveCallbacksAndMessages(null);
        awake.Release();
    }
}
