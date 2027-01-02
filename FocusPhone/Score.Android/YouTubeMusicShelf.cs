using Android.Content;
using Android.Content.PM;
using Android.Media.Browse;
using Codex.Domain.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// Asks YouTube Music's app for its library the way a car screen does, through Android's media browser. An app may turn away
/// anyone it doesn't know, so this only looks, and says what came of it. Main thread only.
/// </summary>
internal static class YouTubeMusicShelf
{
    private const string Tag = "YouTubeMusic"; // not copy: a log source

    private static readonly TimeSpan ConnectPatience = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan ListPatience = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(2);

    /// <summary>What it listed, or why there is nothing to list.</summary>
    public static async Task<(AppShelf? Shelf, string Problem)> LookAsync(Context context)
    {
        var query = new Intent("android.media.browse.MediaBrowserService").SetPackage(YouTubeMusicAccess.Package)!;
        var service = context.PackageManager!.QueryIntentServices(query, PackageInfoFlags.MatchAll)
            .Select(found => found.ServiceInfo).FirstOrDefault(info => info is not null);
        if (service is null)
        {
            HeadLog.Info(Tag, "YOUTUBE LIBRARY TEST no service to ask"); // not copy: a log line
            return (null, "YouTube Music’s app has no library to ask for.");
        }

        var answer = new Answer();
        var browser = new MediaBrowser(context, new ComponentName(service.PackageName!, service.Name!), answer, null);
        try
        {
            browser.Connect();
            var answered = await Task.WhenAny(answer.Connected, Task.Delay(ConnectPatience)) == answer.Connected;
            if (!answered || !await answer.Connected)
            {
                HeadLog.Info(Tag, $"YOUTUBE LIBRARY TEST {(answered ? "turned away" : "not answered")}"); // not copy: a log line
                return (null, answered
                    ? "YouTube Music turned Score away, so Google Takeout is the way to bring your library over."
                    : "YouTube Music didn’t answer. Open it once, then test again.");
            }

            using var stop = new CancellationTokenSource(Longest);
            var shelf = await AppShelf.WalkAsync(browser.Root!, id => OpenAsync(browser, id), stop.Token);
            HeadLog.Info(Tag, shelf.Log());
            return (shelf, string.Empty);
        }
        finally
        {
            browser.Disconnect();
        }
    }

    private static async Task<IReadOnlyList<AppShelfItem>?> OpenAsync(MediaBrowser browser, string id)
    {
        var lines = new Lines();
        browser.Subscribe(id, lines);
        try
        {
            return await Task.WhenAny(lines.Loaded, Task.Delay(ListPatience)) == lines.Loaded ? await lines.Loaded : null;
        }
        finally
        {
            if (browser.IsConnected)
            {
                browser.Unsubscribe(id);
            }
        }
    }

    private sealed class Lines : MediaBrowser.SubscriptionCallback
    {
        private readonly TaskCompletionSource<IReadOnlyList<AppShelfItem>?> loaded = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<AppShelfItem>?> Loaded => loaded.Task;

        public override void OnChildrenLoaded(string parentId, IList<MediaBrowser.MediaItem> children) =>
            loaded.TrySetResult([.. children
                .Where(child => child.MediaId is not null)
                .Select(child => new AppShelfItem(child.MediaId!, child.Description.Title ?? string.Empty, child.IsBrowsable, child.IsPlayable))]);

        public override void OnError(string parentId) => loaded.TrySetResult(null);
    }

    private sealed class Answer : MediaBrowser.ConnectionCallback
    {
        private readonly TaskCompletionSource<bool> connected = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> Connected => connected.Task;

        public override void OnConnected() => connected.TrySetResult(true);

        public override void OnConnectionFailed() => connected.TrySetResult(false);
    }
}
