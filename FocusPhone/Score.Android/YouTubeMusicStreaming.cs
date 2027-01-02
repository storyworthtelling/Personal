using Android.App;
using Android.Content;
using Android.Content.PM;
using Codex.Domain.Music;
using Codex.Infrastructure.Casting;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;
using Storyworthtelling.Cast;
using Storyworthtelling.Voice.Secrets;

namespace Score;

/// <summary>
/// YouTube Music as Score's streaming service, behind a switch in Settings (the owner's request, Dec 2026). Google offers no
/// player for other apps, so its own app plays the songs and Score works it from outside (<see cref="YouTubeMusicEngine"/>).
/// </summary>
public sealed class YouTubeMusicStreaming : StreamingService
{
    public const string ServiceName = "YouTube Music";

    // Between two songs the speaker may say it is idle. Not evidenced.
    private static readonly TimeSpan QuietBetweenSongs = TimeSpan.FromSeconds(6);

    public const string Saved = "savedYouTubeTracks"; // not copy: a preferences file

    // A saved song's search costs one of the hundred YouTube allows in a day, which Discover and Pulp share.
    private const int SearchesForSavedSongs = 40;

    public override string Name => ServiceName;

    public override string IdPrefix => YouTubeMusicCatalogClient.IdPrefix;

    public override string CredentialId => YouTubeMusicCatalogClient.CredentialId;

    public override Type SignInScreen => typeof(YouTubeMusicActivity);

    public override string SavedSongs => Saved;

    public override IReadOnlyList<string> SavedElsewhere => ["savedAppleTracks", "savedTidalTracks"]; // not copy: preferences files

    public override string MoveKey => "becameYouTube"; // not copy: a preferences key

    public override int SearchesADay => SearchesForSavedSongs;

    public override string ReadyWords => "YouTube Music is ready";

    public override string FirstWords => "Set up YouTube Music";

    public override bool IsSignedIn(Context context) => YouTubeMusicAccess.Setup(context).IsReady;

    public override string SignInWords(Context context) => FirstWords;

    public override Task<IStreamingCatalog?> CatalogAsync(Context context, CancellationToken cancellationToken) =>
        Task.FromResult<IStreamingCatalog?>(YouTubeMusicAccess.Key(context) is { } key ? YouTubeMusicAccess.Catalog(key) : null);

    public override Task RestoreAsync(Context context, CancellationToken cancellationToken) =>
        YouTubeMusicAccess.KeyFromVaultAsync(context, cancellationToken);

    public override Task<Func<IStreamEngine>?> PrepareAsync(Application application, CancellationToken cancellationToken) =>
        Task.FromResult<Func<IStreamEngine>?>(() => new YouTubeMusicEngine(application));

    /// <summary>The way YouTube's own apps do it, which Google publishes nothing about (the owner's ruling, Jan 2027: try it).</summary>
    public override IStreamEngine OnSpeaker(CastSession session, TimeSpan patience, Action<TimeSpan, Action> later, Action<string> log) =>
        new SpeakerStream(new YouTubePlayer(session, new YouTubeLounge(HeadHttp.Shared), QuietBetweenSongs),
            "YOUTUBE SPEAKER", patience, YouTubePlayer.Address, later, TimeProvider.System, log); // not copy: a log word
}

/// <summary>What Score needs before it can work YouTube Music's app, and where the YouTube key is kept.</summary>
public static class YouTubeMusicAccess
{
    public const string Package = "com.google.android.apps.youtube.music";

    private const string LogTag = "YouTubeMusic"; // not copy: a log source
    private const string PreferencesName = "youtube_music"; // not copy: a preferences file
    private const string KeyKey = "key";

    public static YouTubeMusicSetup Setup(Context context)
    {
        var app = App(context);
        return new(app is not null, app is { } found && (found.Flags & ApplicationInfoFlags.Suspended) != 0,
            SeesPlayback(context), Android.Provider.Settings.CanDrawOverlays(context), Key(context) is not null);
    }

    public static ComponentName Listener(Context context) => new(context, Java.Lang.Class.FromType(typeof(ScoreSessionAccess)));

    public static string? Key(Context context) => Preferences(context).GetString(KeyKey, null) is { Length: > 0 } key ? key : null;

    public static YouTubeMusicCatalogClient Catalog(string key) =>
        new(HeadHttp.Shared, key, HeadCredentialHealth.Store(), line => HeadLog.Warn(LogTag, line));

    /// <summary>The household's YouTube key, the one Pulp finds trailers with, when this phone has none yet.</summary>
    public static async Task KeyFromVaultAsync(Context context, CancellationToken cancellationToken)
    {
        if (Key(context) is not null)
        {
            return;
        }

        var loaded = await Vault().Service.LoadAsync(cancellationToken);
        if (loaded.Status == SecretsVaultStatus.Loaded && loaded.Vault.Pulp.YouTubeKey is { Length: > 0 } key)
        {
            Keep(context, key);
        }
    }

    /// <summary>Keeps a key typed here on the phone and in the vault, where Pulp and a reset phone find it.</summary>
    public static async Task<bool> KeepKeyAsync(Context context, string key, CancellationToken cancellationToken)
    {
        Keep(context, key);
        HeadCredentialHealth.Store().MarkOk(YouTubeMusicCatalogClient.CredentialId);
        return (await Vault().Service.PublishAsync(
            vault => vault with { Pulp = vault.Pulp with { YouTubeKey = key } }, cancellationToken)).Succeeded;
    }

    private static void Keep(Context context, string key) => Preferences(context).Edit()!.PutString(KeyKey, key)!.Apply();

    private static ISharedPreferences Preferences(Context context) =>
        context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    private static SecretsVaultAccess Vault() => new(new Google.DeviceAccountTokenProvider().GetAccessToken, "Score");

    private static bool SeesPlayback(Context context) =>
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).IsNotificationListenerAccessGranted(Listener(context));

    private static ApplicationInfo? App(Context context)
    {
        try
        {
            return context.PackageManager!.GetApplicationInfo(Package, PackageInfoFlags.MatchAll);
        }
        catch (PackageManager.NameNotFoundException)
        {
            return null;
        }
    }
}
