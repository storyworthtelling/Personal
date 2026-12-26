using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media;
using Android.Media.Browse;
using Android.Media.Session;
using Android.OS;
using Android.Provider;
using Codex.Domain.Music;
using Codex.Ui;
using MediaController = Android.Media.Session.MediaController;

namespace Score;

/// <summary>
/// TIDAL's own app, reached through Android's media controls as a car screen or a headset reaches it: first its media
/// browser service, which needs no permission if TIDAL accepts Score, then the session it has open, which needs
/// notification access. Main thread only.
/// </summary>
internal sealed class TidalApp(Context context) : IDisposable
{
    private const string Package = "com.aspiro.tidal";

    private static readonly TimeSpan ConnectPatience = TimeSpan.FromSeconds(10);

    private MediaBrowser? browser;
    private MediaController? controller;

    public async Task<TidalAppReach> ReachAsync()
    {
        ApplicationInfo app;
        try
        {
            app = context.PackageManager!.GetApplicationInfo(Package, PackageInfoFlags.MatchAll);
        }
        catch (PackageManager.NameNotFoundException)
        {
            return TidalAppReach.NotInstalled;
        }

        if ((app.Flags & ApplicationInfoFlags.Suspended) != 0)
        {
            return TidalAppReach.Suspended;
        }

        if (controller is null && await ConnectAsync() is { } token)
        {
            controller = new MediaController(context, token);
            return TidalAppReach.Direct;
        }

        if (browser is not null)
        {
            return TidalAppReach.Direct;
        }

        controller = null;
        if (!HasAccess(context))
        {
            return TidalAppReach.NoAccess;
        }

        return FindSession() ? TidalAppReach.Session : TidalAppReach.NothingOpen;
    }

    public static bool HasAccess(Context context) =>
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!)
            .IsNotificationListenerAccessGranted(Access(context));

    /// <summary>The screen where the person turns Score's notification access on.</summary>
    public static Intent AccessSettings() => new(Android.Provider.Settings.ActionNotificationListenerSettings);

    /// <summary>Whether TIDAL has a session open now, taking hold of it when it does.</summary>
    public bool FindSession()
    {
        if (browser is not null)
        {
            return true;
        }

        try
        {
            var manager = (MediaSessionManager)context.GetSystemService(Context.MediaSessionService)!;
            controller = manager.GetActiveSessions(Access(context)).FirstOrDefault(session => session.PackageName == Package);
        }
        catch (Java.Lang.SecurityException)
        {
            controller = null;
        }

        return controller is not null;
    }

    /// <summary>Whether TIDAL says it takes this kind of request; it may still take one it doesn't list.</summary>
    public bool Says(long action) => ((controller?.PlaybackState?.Actions ?? 0) & action) != 0;

    public void Ask(TidalAppRequest request, Track track)
    {
        var controls = controller?.GetTransportControls();
        if (request == TidalAppRequest.Link)
        {
            controls?.PlayFromUri(Android.Net.Uri.Parse(TidalAppTest.Link(track)), new Bundle());
            return;
        }

        var hints = new Bundle();
        hints.PutString(MediaStore.ExtraMediaFocus, "vnd.android.cursor.item/audio");
        hints.PutString(MediaStore.ExtraMediaTitle, track.DisplayTitle);
        hints.PutString(MediaStore.ExtraMediaArtist, track.DisplayArtist);
        controls?.PlayFromSearch($"{track.DisplayTitle} {track.DisplayArtist}", hints);
    }

    /// <summary>Opens the song in TIDAL, on the screen.</summary>
    public static Intent Opening(Track track) =>
        new Intent(Intent.ActionView, Android.Net.Uri.Parse(TidalAppTest.Link(track)))
            .SetPackage(Package)!.AddFlags(ActivityFlags.NewTask);

    public void Pause() => controller?.GetTransportControls()?.Pause();

    public TidalAppReading? Read()
    {
        if (controller?.PlaybackState is not { } state)
        {
            return null;
        }

        var playing = state.State == PlaybackStateCode.Playing;
        var position = state.Position;
        if (playing)
        {
            // The position is as of the last update, so it is carried forward to now.
            position += (long)((SystemClock.ElapsedRealtime() - state.LastPositionUpdateTime) * state.PlaybackSpeed);
        }

        var metadata = controller.Metadata;
        var length = metadata?.GetLong(MediaMetadata.MetadataKeyDuration) ?? 0;
        return new TidalAppReading(
            metadata?.GetString(MediaMetadata.MetadataKeyTitle) ?? metadata?.GetString(MediaMetadata.MetadataKeyDisplayTitle),
            playing, position / 1000d, length > 0 ? length / 1000d : null);
    }

    public void Dispose()
    {
        browser?.Disconnect();
        browser = null;
        controller = null;
    }

    private static ComponentName Access(Context context) => new(context, Java.Lang.Class.FromType(typeof(ScoreSessionAccess)));

    private async Task<MediaSession.Token?> ConnectAsync()
    {
        var query = new Intent("android.media.browse.MediaBrowserService").SetPackage(Package)!;
        var service = context.PackageManager!.QueryIntentServices(query, PackageInfoFlags.MatchAll)
            .Select(found => found.ServiceInfo).FirstOrDefault(info => info is not null);
        if (service is null)
        {
            return null;
        }

        MediaBrowser? asking = null;
        try
        {
            var answer = new Answer();
            asking = new MediaBrowser(context, new ComponentName(Package, service.Name!), answer, null);
            asking.Connect();
            if (await Task.WhenAny(answer.Connected, Task.Delay(ConnectPatience)) == answer.Connected && await answer.Connected)
            {
                var token = asking.SessionToken;
                browser = asking;
                asking = null;
                return token;
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Tidal", "asking TIDAL’s app to connect", e);
        }

        asking?.Disconnect();
        return null;
    }

    private sealed class Answer : MediaBrowser.ConnectionCallback
    {
        private readonly TaskCompletionSource<bool> connected = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> Connected => connected.Task;

        public override void OnConnected() => connected.TrySetResult(true);

        public override void OnConnectionFailed() => connected.TrySetResult(false);
    }
}
