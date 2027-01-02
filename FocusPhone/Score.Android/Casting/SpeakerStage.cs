using Android.Content;
using Android.Net.Wifi;
using Android.OS;
using Android.Runtime;
using AndroidX.Media3.Common;
using AndroidX.Media3.DataSource;
using Codex.Domain.Car;
using Codex.Domain.Music;
using Codex.Infrastructure.Casting;
using Codex.Ui;
using Storyworthtelling.Cast;

namespace Score;

/// <summary>What a speaker's own sound is to the player that stands for it.</summary>
internal interface ISpeakerSound
{
    int Volume { get; }

    bool Muted { get; }

    float Speed { get; }

    void SetVolume(int volume);

    void SetMuted(bool muted);

    void SetSpeed(float speed);

    /// <summary>A streamed song the speaker couldn't play was stepped past.</summary>
    void PassedOver(string title);
}

/// <summary>
/// One speaker, or a group, with Score's queue on it: the line to it, the server it fetches its songs from, and the player
/// that stands for it in Score's session. Main thread only.
/// </summary>
internal sealed class SpeakerStage : Java.Lang.Object, ISpeakerSound, IPlayerListener
{
    /// <summary>How finely the phone's volume keys turn a speaker.</summary>
    public const int VolumeSteps = 20;

    private const string Tag = "Speakers"; // not copy: a log tag

    // A speaker opens a player before it can sound, which takes an old one a while. Not evidenced.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    // Paused this long, it goes back to the phone, still paused, rather than keep the phone awake all night.
    private static readonly TimeSpan IdleFor = TimeSpan.FromMinutes(20);

    private readonly Context context;
    private readonly CastSession session;
    private readonly SongServer server;
    private readonly IDataSourceFactory songs;
    private readonly Handler main = new(Looper.MainLooper!);
    private readonly Action idle;
    private readonly PowerManager.WakeLock awake;
    private readonly WifiManager.WifiLock wifi;
    private IReadOnlyList<MediaItem> queue = [];

    /// <param name="songs">Opens whatever Score plays: a Drive file, a download, an episode.</param>
    /// <param name="ended">It is over, with nobody here ending it.</param>
    /// <param name="idle">It has been paused a long time.</param>
    public SpeakerStage(
        Context context, Speaker speaker, CastSession session, IDataSourceFactory songs, Action<SpeakerStage, SessionEnd> ended, Action<SpeakerStage> idle)
    {
        this.context = context;
        this.session = session;
        this.songs = songs;
        this.idle = () => idle(this);
        Speaker = speaker;
        server = new SongServer(session.Here ?? throw new IOException("The line to the speaker has no address here."),
            failure => HeadLog.Quiet(Tag, "SPEAKER a song couldn’t be passed along", failure));

        void Later(TimeSpan wait, Action act) => main.PostDelayed(act, (long)wait.TotalMilliseconds);
        void Log(string line) => HeadLog.Warn(Tag, line);
        var engine = new MixedEngine(
            StreamingService.Current.OnSpeaker(session, Patience, Later, Log),
            new SpeakerFiles(session, Song, Later, TimeProvider.System, Log),
            new QueueClock(context), act => act(), line => HeadLog.Info(Tag, line));
        Player = new StreamSessionPlayer(Looper.MainLooper!, engine, items => queue = items, this);
        Player.AddListener(this);

        session.VolumeChanged += () => main.Post(Player.Refresh);
        session.Ended += how => main.Post(() => ended(this, how));

        awake = ((PowerManager)context.GetSystemService(Context.PowerService)!).NewWakeLock(WakeLockFlags.Partial, "score:speaker")!;
        awake.Acquire();
#pragma warning disable CA1422, CS0618 // the newer mode works only with the screen on, and the phone is usually in a pocket
        wifi = ((WifiManager)context.GetSystemService(Context.WifiService)!).CreateWifiLock(Android.Net.WifiMode.FullHighPerf, "score:speaker")!;
#pragma warning restore CA1422, CS0618
        wifi.Acquire();
        main.PostDelayed(this.idle, (long)IdleFor.TotalMilliseconds);
    }

    public Speaker Speaker { get; }

    public StreamSessionPlayer Player { get; }

    /// <summary>The streamed songs stepped past since it began, each once.</summary>
    public List<string> Passed { get; } = [];

    public event Action? PassedChanged;

    public int Volume => (int)Math.Round(session.Volume * VolumeSteps);

    public bool Muted => session.Muted;

    public float Speed { get; private set; } = 1f;

    public void SetVolume(int volume) => session.SetVolume((double)volume / VolumeSteps);

    public void SetMuted(bool muted) => session.SetMuted(muted);

    public void SetSpeed(float speed)
    {
        Speed = Math.Clamp(speed, 0.5f, 2f);
        session.SetRate(Speed);
    }

    public void PassedOver(string title)
    {
        if (!Passed.Contains(title))
        {
            Passed.Add(title);
            PassedChanged?.Invoke();
        }
    }

    public Task<IReadOnlyList<GroupMember>> MembersAsync(CancellationToken cancellation) =>
        Task.Run(() => session.MembersAsync(cancellation), cancellation);

    public void OnIsPlayingChanged(bool isPlaying)
    {
        main.RemoveCallbacks(idle);
        if (!isPlaying)
        {
            main.PostDelayed(idle, (long)IdleFor.TotalMilliseconds);
        }
    }

    /// <summary>Lets the speaker go, which closes the player on it.</summary>
    public async Task CloseAsync()
    {
        main.RemoveCallbacks(idle);
        Player.Release();
        try
        {
            using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Task.Run(() => session.LeaveAsync(wait.Token));
        }
        catch (Exception failure)
        {
            HeadLog.Quiet(Tag, "SPEAKER didn’t close cleanly", failure);
        }
        finally
        {
            await server.DisposeAsync();
            wifi.Release();
            awake.Release();
        }
    }

    private CastSong Song(int place)
    {
        var item = queue[place];
        var words = item.MediaMetadata;
        var feed = words?.Extras?.GetString(PodcastsArea.FeedIdExtraKey);
        var uri = item.PlaybackProperties?.Uri;
        var cover = feed is null ? CarArt.Song(item.MediaId ?? string.Empty) : CarArt.Show(feed);
        var part = PartOf(item);
        var from = TimeSpan.FromMilliseconds(part?.StartPositionMs ?? 0);
        return new CastSong(
            server.Serve((at, _) => Task.Run(() => Open(uri, at))),
            words?.Title?.ToString() ?? string.Empty,
            words?.Artist?.ToString(),
            words?.AlbumTitle?.ToString(),
            server.Serve((at, _) => Task.Run(() => Cover(cover, at)), "image/jpeg"), // not copy: a media type
            from,
            part is { EndPositionMs: > 0 } ? TimeSpan.FromMilliseconds(part.EndPositionMs) - from : null);
    }

    // Media3 1.5's binding leaves this field out.
    private static MediaItem.ClippingConfiguration? PartOf(MediaItem item)
    {
        var type = JNIEnv.GetObjectClass(item.Handle);
        try
        {
            var field = JNIEnv.GetFieldID(type, "clippingConfiguration", "Landroidx/media3/common/MediaItem$ClippingConfiguration;");
            var part = JNIEnv.GetObjectField(item.Handle, field);
            GC.KeepAlive(item);
            return GetObject<MediaItem.ClippingConfiguration>(part, JniHandleOwnership.TransferLocalRef);
        }
        finally
        {
            JNIEnv.DeleteLocalRef(type);
        }
    }

    private SongBytes Open(Android.Net.Uri? uri, long at)
    {
        var source = songs.CreateDataSource() ?? throw new InvalidOperationException("No source for a song.");
        try
        {
            var left = source.Open(new DataSpec.Builder().SetUri(uri ?? throw new InvalidDataException("A song with no address."))!.SetPosition(at)!.Build()!);
            return new SongBytes(new SourceStream(source), left >= 0 ? at + left : null);
        }
        catch (Java.IO.IOException failure)
        {
            source.Close();
            throw DataSourceException.IsCausedByPositionOutOfRange(failure)
                ? new ArgumentOutOfRangeException(nameof(at))
                : new IOException("A song’s source wouldn’t open.", failure);
        }
    }

    private SongBytes Cover(string key, long at)
    {
        var picture = File.OpenRead(CarPictures.Find(context, key) ?? throw new FileNotFoundException("No cover for that."));
        picture.Position = at;
        return new SongBytes(picture, picture.Length);
    }

    /// <summary>A Media3 source read as a stream, front to back.</summary>
    private sealed class SourceStream(IDataSource source) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            count == 0 ? 0 : Math.Max(0, source.Read(buffer, offset, count)); // Media3 says the end with -1

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            source.Close();
            base.Dispose(disposing);
        }
    }
}
