using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.ExoPlayer;
using AndroidX.Media3.ExoPlayer.Source;
using Codex.Domain.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// The crossfade (the Score card's board 7), by a tail player. Near a song's end, a second ExoPlayer with no
/// session opens the same song at the moment the fade will begin and waits there; when the main player reaches
/// it, the tail plays the song's last seconds and fades down while the main player moves on to the next song and
/// fades up. The media session, its queue and its controls never change hands, so the lock screen, the
/// headphones, the watch and the listening log see one ordinary song change. The tail shares the main player's
/// audio session, so the equalizer is on both.
///
/// Whether a change fades, and for how long, is <see cref="Crossfade.Between"/>; this only carries it out. A tail
/// not ready when the fade is due, a pause, a skip or a seek leaves the song to end as it would have, gapless.
/// Main thread only.
/// </summary>
internal sealed class Crossfader : Java.Lang.Object, IPlayerListener
{
    // How long before the fade the tail opens the song, so it is buffered at the right place when the fade begins.
    private static readonly TimeSpan Lead = TimeSpan.FromSeconds(6);

    private const long IdleTickMs = 500;
    private const long CloseTickMs = 40;

    private readonly IExoPlayer main;
    private readonly IExoPlayer tail;
    private readonly Func<MediaItem, FadeSide> sideOf;
    private readonly Action volumeChanged;
    private readonly Handler handler;
    private readonly Java.Lang.Runnable ticker;

    private Armed? armed;
    private Fading? fading;
    private bool stopped;

    public Crossfader(Android.Content.Context context, IExoPlayer main, IMediaSourceFactory sources,
        Func<MediaItem, FadeSide> sideOf, Action volumeChanged, Handler handler)
    {
        this.main = main;
        this.sideOf = sideOf;
        this.volumeChanged = volumeChanged;
        this.handler = handler;

        // No audio focus of its own (the main player holds it), and nothing on the session.
        var attributes = new AudioAttributes.Builder()
            .SetUsage(C.UsageMedia)!
            .SetContentType(C.AudioContentTypeMusic)!
            .Build()!;
        tail = new ExoPlayerBuilder(context)
            .SetMediaSourceFactory(sources)
            .SetAudioAttributes(attributes, false)
            .Build()!;
        tail.Volume = 0f;
        main.AddListener(this);
        ticker = new Java.Lang.Runnable(Tick);
        handler.Post(ticker);
    }

    /// <summary>Whether a fade is under way: the song playing is then the incoming one, whose loudness isn't the tail's.</summary>
    public bool IsFading => fading is not null;

    /// <summary>What the main player's volume is multiplied by: below one while the next song fades up.</summary>
    public float MainGain { get; private set; } = 1f;

    /// <summary>The volume the outgoing song played at, set by sound check as it played.</summary>
    public float TailVolume { get; set; } = 1f;

    public void Stop()
    {
        stopped = true;
        handler.RemoveCallbacks(ticker);
        main.RemoveListener(this);
        Finish();
        tail.Release();
    }

    // A pause, a skip, a seek or a new queue during a fade ends it at once; before one, it drops what was armed.
    public void OnIsPlayingChanged(bool isPlaying)
    {
        if (!isPlaying && !main.PlayWhenReady)
        {
            Finish();
        }
    }

    public void OnMediaItemTransition(MediaItem? mediaItem, int reason)
    {
        if (fading is { } fade && mediaItem?.MediaId != fade.IncomingId)
        {
            Finish();
        }
    }

    private void Tick()
    {
        if (stopped)
        {
            return;
        }

        var next = IdleTickMs;
        try
        {
            next = fading is not null ? StepFade() : armed is not null ? StepArmed() : StepIdle();
        }
        catch (Exception e)
        {
            // A crossfade that goes wrong must never stop the music: let it go and play on, gapless.
            HeadLog.Quiet("Crossfade", "CROSSFADE let go", e);
            Finish();
        }
        handler.PostDelayed(ticker, next);
    }

    private long StepIdle()
    {
        if (!main.IsPlaying || main.RepeatMode == BasePlayer.InterfaceConsts.RepeatModeOne
            || main.CurrentMediaItem is not { } current || main.Duration <= 0)
        {
            return IdleTickMs;
        }
        var nextIndex = main.NextMediaItemIndex;
        if (nextIndex == C.IndexUnset || main.GetMediaItemAt(nextIndex) is not { } incoming)
        {
            return IdleTickMs;
        }

        var length = TimeSpan.FromMilliseconds(main.Duration);
        var fade = Crossfade.Between(MusicSettingsStore.Crossfade,
            Measured(sideOf(current), length), sideOf(incoming));
        if (fade is not { } seconds)
        {
            return IdleTickMs;
        }

        var position = TimeSpan.FromMilliseconds(main.CurrentPosition);
        var start = length - seconds;
        if (position >= start || position < start - Lead)
        {
            // Too early to open it, or a seek landed past the start: this one ends as it would have.
            return IdleTickMs;
        }

        tail.SetAudioSessionId(main.AudioSessionId);
        tail.Volume = 0f;
        tail.SetMediaItem(current, (long)start.TotalMilliseconds);
        tail.Prepare();
        armed = new Armed(current.MediaId!, incoming.MediaId!, start, seconds);
        return CloseTickMs;
    }

    private long StepArmed()
    {
        var arm = armed!;
        if (!main.IsPlaying || main.CurrentMediaItem?.MediaId != arm.OutgoingId)
        {
            Finish();
            return IdleTickMs;
        }
        if (TimeSpan.FromMilliseconds(main.CurrentPosition) < arm.Start)
        {
            return CloseTickMs;
        }
        if (tail.PlaybackState != BasePlayer.InterfaceConsts.StateReady)
        {
            // Not buffered in time (a slow Drive fetch): no fade this once, and the song ends as it would have.
            HeadLog.Info("Crossfade", "CROSSFADE skipped: the tail wasn't ready");
            Finish();
            return IdleTickMs;
        }

        armed = null;
        tail.Volume = TailVolume;
        tail.Play();
        fading = new Fading(arm.IncomingId, SystemClock.ElapsedRealtime(), arm.Length);
        SetMainGain(0f);
        main.SeekToNextMediaItem();
        return CloseTickMs;
    }

    private long StepFade()
    {
        var fade = fading!;
        var through = (SystemClock.ElapsedRealtime() - fade.StartedAt) / fade.Length.TotalMilliseconds;
        if (through >= 1)
        {
            Finish();
            return IdleTickMs;
        }
        var (outgoing, incoming) = Crossfade.Gains(through);
        tail.Volume = (float)(TailVolume * outgoing);
        SetMainGain((float)incoming);
        return CloseTickMs;
    }

    private void Finish()
    {
        armed = null;
        fading = null;
        if (tail.MediaItemCount > 0)
        {
            tail.Stop();
            tail.ClearMediaItems();
        }
        tail.Volume = 0f;
        SetMainGain(1f);
    }

    private void SetMainGain(float gain)
    {
        if (Math.Abs(MainGain - gain) < 0.001f)
        {
            return;
        }
        MainGain = gain;
        volumeChanged();
    }

    private static FadeSide Measured(FadeSide side, TimeSpan length) => side with { Length = length };

    private sealed record Armed(string OutgoingId, string IncomingId, TimeSpan Start, TimeSpan Length);

    private sealed record Fading(string IncomingId, long StartedAt, TimeSpan Length);
}
