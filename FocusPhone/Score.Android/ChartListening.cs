using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.OS;
using Android.Views;
using AndroidX.Media3.Common;
using Codex.Domain.Charts;
using Codex.Domain.Music;
using Encoding = Android.Media.Encoding;

namespace Score;

/// <summary>
/// Hears a streamed song through the microphone for its chart (the owner's approved boards 2 and 3, Dec 2026): the song
/// plays aloud from its start and is recorded in one piece, and nothing is worked out until it has ended. The recording is
/// only ever in memory. Anything that breaks the take (a call, a pause, a stall, leaving Score) throws it away. All of it
/// runs on the main thread but the recording itself.
/// </summary>
internal sealed class ChartListening
{
    public const int PermissionCode = 7304;

    private const int TickMs = 250;

    // The room is heard alone for a moment before the song starts over it.
    private const int RoomFirstMs = 2_000;
    private static readonly TimeSpan LongestStart = TimeSpan.FromSeconds(30);

    internal enum Phase
    {
        /// <summary>Something has to be put right before it can start; <see cref="Say"/> says what.</summary>
        Waiting,
        Hearing,

        /// <summary>The song has been heard, and the owner is asked whether it will do.</summary>
        Asking,
        Stopped,
    }

    private readonly Activity host;
    private readonly MusicLibrary library;
    private readonly ScorePlayback playback;
    private readonly AudioManager audio;
    private readonly Handler handler = new(Looper.MainLooper!);

    private Recording? recording;
    private OneTake take = new();
    private HeardSong? heard;
    private bool begun;
    private int run;

    public ChartListening(Activity host, MusicLibrary library, ScorePlayback playback)
    {
        this.host = host;
        this.library = library;
        this.playback = playback;
        audio = (AudioManager)host.GetSystemService(Context.AudioService)!;
        playback.StreamFailed += _ => DidNotPlay();
        playback.StreamReachable += reachable =>
        {
            if (!reachable)
            {
                DidNotPlay();
            }
        };
    }

    public Track? Song { get; private set; }

    public Phase Now { get; private set; }

    /// <summary>The page's sentence while it waits or once it has stopped.</summary>
    public string Say { get; private set; } = string.Empty;

    public RoomState Room { get; private set; }

    public bool HasStarted => begun;

    public TimeSpan At { get; private set; }

    public IReadOnlyList<RoomStroke> Strokes { get; private set; } = [];

    public IReadOnlyList<LoudStretch> Loud => heard?.Loud ?? [];

    /// <summary>The page should be drawn again.</summary>
    public event Action? Changed;

    /// <summary>A little more has been heard.</summary>
    public event Action? Ticked;

    /// <summary>The song was heard, and its chart can be made.</summary>
    public event Action<Track, HeardSong>? Ready;

    public void Begin(Track song)
    {
        LetGo();
        Song = song;
        if (Headphones())
        {
            Turn(Phase.Waiting, ListeningWords.TakeOutHeadphones);
            return;
        }
        if (host.CheckSelfPermission(Android.Manifest.Permission.RecordAudio) != Permission.Granted)
        {
            Turn(Phase.Waiting, ListeningWords.AllowMicrophone);
            host.RequestPermissions([Android.Manifest.Permission.RecordAudio], PermissionCode);
            return;
        }
        if (audio.GetStreamVolume(Android.Media.Stream.Music) == 0)
        {
            Turn(Phase.Waiting, ListeningWords.TurnItUp);
            return;
        }

        Speakers.ComeHome(play: false); // it is this phone that is heard
        playback.Controller?.Pause();
        try
        {
            recording = new Recording(audio, song.Duration > TimeSpan.Zero ? song.Duration : ChartWords.Longest);
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Chart", "The microphone wouldn’t open", e);
            Stop(WhyStopped.MicrophoneFailed);
            return;
        }

        host.Window?.AddFlags(WindowManagerFlags.KeepScreenOn); // the screen going off would end the recording
        Turn(Phase.Hearing);
        var mine = run;
        var opened = DateTimeOffset.UtcNow;
        handler.PostDelayed(() =>
        {
            if (mine == run)
            {
                library.PlayPassage(song, TimeSpan.Zero);
            }
        }, RoomFirstMs);
        handler.PostDelayed(Tick, TickMs);

        void Tick()
        {
            if (mine != run)
            {
                return;
            }

            Look(song, opened);
            if (mine == run)
            {
                handler.PostDelayed(Tick, TickMs);
            }
        }
    }

    /// <summary>The answer to being asked for the microphone.</summary>
    public void OnPermission(bool allowed)
    {
        if (Song is { } song && Now == Phase.Waiting && allowed)
        {
            Begin(song);
        }
    }

    /// <summary>Score is no longer in front, where Android stops it hearing.</summary>
    public void Left()
    {
        if (Song is not null && Now == Phase.Hearing)
        {
            Stop(WhyStopped.Left);
        }
    }

    /// <summary>The recording will do as it is: the loud bars are left blank.</summary>
    public void MakeAnyway()
    {
        if (Song is { } song && heard is { } kept)
        {
            PutAway();
            Ready?.Invoke(song, kept);
        }
    }

    /// <summary>Stops listening and forgets the song; what was heard goes with it.</summary>
    public void PutAway()
    {
        if (Song is null)
        {
            return;
        }

        var hearing = Now == Phase.Hearing;
        LetGo();
        if (hearing)
        {
            playback.Controller?.Pause();
        }
        Song = null;
    }

    private void Look(Track song, DateTimeOffset opened)
    {
        var (seconds, dead, full) = recording!.Measure();
        if (dead)
        {
            Stop(WhyStopped.MicrophoneTaken);
            return;
        }
        if (Headphones())
        {
            Stop(WhyStopped.Headphones);
            return;
        }

        var controller = playback.Controller;
        var here = playback.CurrentMediaId == song.Id;
        if (!begun)
        {
            begun = here && playback.IsPlaying && playback.Position > TimeSpan.Zero
                && DateTimeOffset.UtcNow - opened > TimeSpan.FromMilliseconds(RoomFirstMs);
            if (!begun)
            {
                if (DateTimeOffset.UtcNow - opened > LongestStart)
                {
                    Stop(WhyStopped.NeverStarted);
                    return;
                }
                Ticked?.Invoke();
                return;
            }
        }

        if (ListeningWords.IsOnlyAClip(playback.Duration, song.Duration))
        {
            Stop(WhyStopped.OnlyAClip);
            return;
        }
        if (here && (controller?.PlaybackState == BasePlayer.InterfaceConsts.StateEnded || full) && take.Start is { } start)
        {
            Finish(song, start);
            return;
        }
        if (!here || controller is null or { PlayWhenReady: false })
        {
            Stop(WhyStopped.Paused);
            return;
        }

        take.Observe(seconds, playback.Position.TotalSeconds);
        if (take.Broken)
        {
            Stop(WhyStopped.Stalled);
            return;
        }

        At = playback.Position;
        (Room, Strokes) = recording.Judge(room => (room.Now(take.Start),
            take.Start is { } from ? room.Strokes(from, Length(song).TotalSeconds, Loudness.Strokes) : []));
        Ticked?.Invoke();
    }

    private TimeSpan Length(Track song) => song.Duration > TimeSpan.Zero ? song.Duration : playback.Duration;

    private void Finish(Track song, double start)
    {
        var (sound, end) = recording!.Close();
        var room = recording.Judge(watch => (Loud: watch.Loud(start, end), Faint: watch.IsFaint(start, end),
            Strokes: watch.Strokes(start, end - start, Loudness.Strokes), Line: ListeningWords.Log(watch, start, end)));
        AudioDiagnostics.LogInfo("Chart", room.Line);
        var from = Math.Clamp((int)(start * NoteFinder.SampleRate), 0, sound.Length);
        var kept = new HeardSong(sound[from..], room.Loud);
        LetGo();
        if (room is { Loud.Count: 0, Faint: false })
        {
            Song = null;
            Ready?.Invoke(song, kept);
            return;
        }

        heard = kept;
        (Strokes, At) = (room.Strokes, TimeSpan.FromSeconds(end - start));
        Turn(Phase.Asking, room.Loud.Count > 0 ? ListeningWords.WhereLoud(room.Loud) : ListeningWords.FaintOverall);
    }

    private void DidNotPlay()
    {
        if (Song is not null && Now == Phase.Hearing)
        {
            Stop(WhyStopped.NeverStarted);
        }
    }

    private void Stop(WhyStopped why)
    {
        AudioDiagnostics.LogInfo("Chart", ListeningWords.Log(why, recording?.Measure().Seconds ?? 0));
        LetGo();
        playback.Controller?.Pause();
        Turn(Phase.Stopped, ListeningWords.Why(why));
    }

    private void LetGo()
    {
        run++;
        recording?.Close();
        recording = null;
        heard = null;
        take = new OneTake();
        begun = false;
        Room = RoomState.Settling;
        Strokes = [];
        At = TimeSpan.Zero;
        host.Window?.ClearFlags(WindowManagerFlags.KeepScreenOn);
    }

    private void Turn(Phase phase, string say = "")
    {
        (Now, Say) = (phase, say);
        Changed?.Invoke();
    }

    // Only what can't be anything but headphones: a Bluetooth speaker and Bluetooth earphones look alike, and earphones
    // leave the song too faint to hear, which the page says.
    private bool Headphones() => (audio.GetDevices(GetDevicesTargets.Outputs) ?? []).Any(device => device.Type
        is AudioDeviceType.WiredHeadphones or AudioDeviceType.WiredHeadset or AudioDeviceType.UsbHeadset
        or AudioDeviceType.BleHeadset or AudioDeviceType.HearingAid);

    /// <summary>The microphone, from when it is opened until it is closed, on a thread of its own.</summary>
    private sealed class Recording
    {
        private const int MicrophoneRate = 48_000;
        private static readonly TimeSpan Around = TimeSpan.FromSeconds(45); // the wait for the song to start, and its tail

        private readonly Lock gate = new();
        private readonly AudioRecord microphone;
        private readonly Thread hearing;
        private readonly RoomWatch room = new(NoteFinder.SampleRate);
        private readonly float[] sound;
        private int count;
        private volatile bool closed;
        private volatile bool failed;

        public Recording(AudioManager audio, TimeSpan song)
        {
            var least = AudioRecord.GetMinBufferSize(MicrophoneRate, ChannelIn.Mono, Encoding.Pcm16bit);
            // Heard as it is, with none of the leveling and noise removal a call gets, which would eat the music.
            var source = audio.GetProperty(AudioManager.PropertySupportAudioSourceUnprocessed) == "true" // not copy: Android's word
                ? AudioSource.Unprocessed
                : AudioSource.VoiceRecognition;
            microphone = new AudioRecord(source, MicrophoneRate, ChannelIn.Mono, Encoding.Pcm16bit, Math.Max(least, MicrophoneRate));
            try
            {
                if (microphone.State != State.Initialized)
                {
                    throw new InvalidOperationException("The microphone was refused.");
                }
                sound = new float[(int)((song + Around).TotalSeconds * NoteFinder.SampleRate)];
                microphone.StartRecording();
                if (microphone.RecordingState != RecordState.Recording)
                {
                    throw new InvalidOperationException("The microphone didn’t start.");
                }
            }
            catch
            {
                microphone.Release();
                throw;
            }

            hearing = new Thread(Hear) { IsBackground = true, Name = "chart-listening", Priority = System.Threading.ThreadPriority.AboveNormal };
            hearing.Start();
        }

        /// <summary>How much has been heard, whether the microphone gives nothing, and whether there is room for more.</summary>
        public (double Seconds, bool Dead, bool Full) Measure()
        {
            lock (gate)
            {
                return ((double)count / NoteFinder.SampleRate, failed || room.IsDead, count == sound.Length);
            }
        }

        public T Judge<T>(Func<RoomWatch, T> ask)
        {
            lock (gate)
            {
                return ask(room);
            }
        }

        /// <summary>Stops, and hands over what was heard with its length in seconds.</summary>
        public (ReadOnlyMemory<float> Sound, double Seconds) Close()
        {
            closed = true;
            hearing.Join(TimeSpan.FromSeconds(1));
            lock (gate)
            {
                return (sound.AsMemory(0, count), (double)count / NoteFinder.SampleRate);
            }
        }

        private void Hear()
        {
            try
            {
                var resampler = new Resampler(MicrophoneRate, NoteFinder.SampleRate);
                var heard = new short[MicrophoneRate / 20];
                var piece = new float[heard.Length];
                while (!closed)
                {
                    var read = microphone.Read(heard, 0, heard.Length);
                    if (read < 0)
                    {
                        failed = true;
                        return;
                    }
                    for (var i = 0; i < read; i++)
                    {
                        piece[i] = heard[i] / 32_768f;
                    }
                    lock (gate)
                    {
                        var from = count;
                        resampler.Take(piece.AsSpan(0, read), sample =>
                        {
                            if (count < sound.Length)
                            {
                                sound[count++] = sample;
                            }
                        });
                        room.Take(sound.AsSpan(from, count - from));
                    }
                }
            }
            catch (Exception e)
            {
                failed = true;
                AudioDiagnostics.LogWarning("Chart", "Listening failed", e);
            }
            finally
            {
                microphone.Stop();
                microphone.Release();
            }
        }
    }
}
