using Android.Content;
using Android.Media;
using Android.OS;
using Android.Webkit;
using Codex.Domain.Credentials;
using Codex.Domain.Music;
using Codex.Domain.Web;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;
using Storyworthtelling.Voice.Health;

namespace Score;

/// <summary>
/// Apple Music's player as <see cref="StreamSessionPlayer"/> drives it, in a page nobody sees
/// (<see cref="AppleMusicPage"/>). The page is made at the first song rather than when Score opens, since it is a browser's
/// worth of memory, and made again when the sign-in changes, when Android ends it, or when a song never got going: a lost
/// network can leave Apple's script waiting for good.
///
/// <para>Always 1x: speed is a podcast's alone (owner's ruling).</para>
/// </summary>
internal sealed class AppleMusicEngine : IStreamEngine
{
    private const string LogTag = "AppleMusicEngine"; // not copy: a log source

    private static bool keyWorksSaid;

    private readonly Context context;
    private readonly AppleMusicStore store;
    private readonly PlaybackWish wish = new();
    private readonly HeadphonesOut headphones;
    private AppleMusicPage? page;
    private string? pageSignIn;
    private int load;
    private bool settled = true;
    private DateTimeOffset loadedAt;
    private double heardPosition;
    private DateTimeOffset heardAt;

    public AppleMusicEngine(Context context)
    {
        this.context = context;
        store = new AppleMusicStore(context);
        headphones = new HeadphonesOut(this);
        context.RegisterReceiver(headphones, new IntentFilter(AudioManager.ActionAudioBecomingNoisy), ReceiverFlags.NotExported);
    }

    public event Action<string?>? TrackEnded;

    public event Action<StreamFailure, string?>? PlaybackError;

    public event Action? StateChanged;

    public event Action<bool>? PlayingChanged;

    public string Service => AppleMusicStreaming.ServiceName;

    // The first song also brings in the page, Apple's script and a playback license.
    public TimeSpan Patience => StreamStartWatch.Patience * 2;

    public StreamEngineState State { get; private set; } = StreamEngineState.Loading;

    public string? StateName { get; private set; }

    // The page says where it is about once a second; between two sayings the song goes on.
    public double PositionSeconds
    {
        get
        {
            var at = heardPosition + (State == StreamEngineState.Playing ? (DateTimeOffset.UtcNow - heardAt).TotalSeconds : 0);
            return DurationSeconds is { } length ? Math.Min(at, length) : at;
        }
    }

    public double? DurationSeconds { get; private set; }

    public StreamPreview? Preview { get; private set; }

    public void Load(string songId)
    {
        if (page is not null && (pageSignIn != SignInNow() || (!settled && DateTimeOffset.UtcNow - loadedAt >= StreamStartWatch.Patience)))
        {
            ClosePage();
        }

        load++;
        settled = false;
        loadedAt = DateTimeOffset.UtcNow;
        wish.Load();
        Preview = null;
        DurationSeconds = null;
        Hear(StreamEngineState.Loading, 0, null);
        (page ??= OpenPage()).Say(AppleMusicWire.Load(load, songId));
    }

    public void Play()
    {
        wish.Ask(play: true, DateTimeOffset.UtcNow);
        page?.Say(AppleMusicWire.Play());
    }

    public void Pause()
    {
        wish.Ask(play: false, DateTimeOffset.UtcNow);
        page?.Say(AppleMusicWire.Pause());
    }

    public void Seek(double seconds)
    {
        heardPosition = seconds;
        heardAt = DateTimeOffset.UtcNow;
        page?.Say(AppleMusicWire.Seek(seconds));
    }

    public void Release()
    {
        context.UnregisterReceiver(headphones);
        ClosePage();
    }

    // Both tokens: a new key or a new person each need a page that starts with them.
    private string SignInNow() => $"{store.DeveloperToken?.Value} {store.UserToken}";

    private AppleMusicPage OpenPage()
    {
        pageSignIn = SignInNow();
        var opened = new AppleMusicPage(context, WebPosture.MusicPlayer, Heard, Gone, new AppleMusicPage.Chrome());
        // A page with no window is the first thing Android slows down, and this one is making the sound.
        opened.View.SetRendererPriorityPolicy(RendererPriority.Important, waivedWhenNotVisible: false);
        opened.Say(AppleMusicWire.Configure(store.DeveloperToken?.Value ?? string.Empty, store.UserToken));
        if (wish.Playing)
        {
            opened.Say(AppleMusicWire.Play());
        }

        return opened;
    }

    // Closed a moment later: this is often called from the page's own word, and a page can't be ended while it is speaking.
    private void ClosePage()
    {
        if (page is { } closing)
        {
            page = null;
            new Handler(Looper.MainLooper!).Post(closing.Close);
        }
    }

    private void Gone()
    {
        page = null;
        if (!settled || wish.Playing)
        {
            Fail(StreamFailure.Retryable, "PAGE_GONE"); // not copy: a log word
        }
    }

    private void Heard(AppleMusicEvent said)
    {
        switch (said)
        {
            case AppleMusicEvent.Moved moved when moved.Load == load:
                DurationSeconds = moved.Length ?? DurationSeconds;
                Hear(moved.State, moved.Position, moved.Word);
                Follow(moved.State);
                break;
            case AppleMusicEvent.Ended ended when ended.Load == load:
                settled = true;
                TrackEnded?.Invoke(null);
                break;
            case AppleMusicEvent.Preview clip when clip.Load == load:
                Preview = StreamPreview.Unsaid;
                break;
            case AppleMusicEvent.Failed failed when failed.Load == load:
                _ = ExplainAsync(failed);
                break;
        }
    }

    private void Hear(StreamEngineState state, double position, string? word)
    {
        var changed = state != State || word is null;
        State = state;
        StateName = word;
        heardPosition = position;
        heardAt = DateTimeOffset.UtcNow;
        if (state == StreamEngineState.Playing)
        {
            settled = true;
            SayTheKeyWorks();
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    // A call takes the sound and gives it back, and the page stops and starts with nobody asking.
    private void Follow(StreamEngineState state)
    {
        if (wish.Observe(state, DateTimeOffset.UtcNow) is { } playing)
        {
            PlayingChanged?.Invoke(playing);
        }
    }

    private void Fail(StreamFailure failure, string code)
    {
        settled = true;
        // The next song starts with a fresh page: what broke this one may be in it.
        ClosePage();
        wish.Ask(play: false, DateTimeOffset.UtcNow);
        PlaybackError?.Invoke(failure, code);
    }

    // The song is over the moment it fails; only what to call it waits on Apple, and not for long.
    private async Task ExplainAsync(AppleMusicEvent.Failed failed)
    {
        settled = true;
        var failure = failed.Failure;
        try
        {
            using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            failure = await new AppleMusicCatalogClient(HeadHttp.Shared, store.DeveloperToken?.Value ?? string.Empty, store.Storefront)
                .ExplainAsync(failure, store.UserToken, patience.Token);
        }
        catch (Exception e)
        {
            HeadLog.Quiet(LogTag, "APPLE MUSIC failure not explained", e); // not copy: a log line
        }

        if (failed.Load != load)
        {
            return; // another song has gone in since
        }

        Refused(failure);
        Fail(failure, failed.Code);
    }

    private void Refused(StreamFailure failure)
    {
        if (failure == StreamFailure.KeyRefused)
        {
            var access = new AppleMusicAccess(context);
            access.KeyRefused();
            _ = access.DeveloperTokenAsync(CancellationToken.None); // the vault may hold a newer key
        }
        else if (failure == StreamFailure.NotSignedIn)
        {
            new AppleMusicAccess(context).SignInEnded();
        }
    }

    private static void SayTheKeyWorks()
    {
        if (keyWorksSaid)
        {
            return;
        }

        keyWorksSaid = true;
        var health = HeadCredentialHealth.Store();
        if (health.Load().Get(CredentialIds.AppleMusic).Status != CredentialStatus.Ok)
        {
            health.MarkOk(CredentialIds.AppleMusic);
        }
    }

    /// <summary>Headphones pulled out stop the music, as they do for the owner's own files.</summary>
    private sealed class HeadphonesOut(AppleMusicEngine engine) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.Action == AudioManager.ActionAudioBecomingNoisy && engine.wish.Playing)
            {
                engine.Pause();
                engine.PlayingChanged?.Invoke(false);
            }
        }
    }
}
