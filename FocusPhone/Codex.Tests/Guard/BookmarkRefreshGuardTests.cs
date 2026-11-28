using System.IO;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The home screen asks the notification listener to re-broadcast its bookmarks on resume and on a
/// timer, and the listener answers that request. Without both ends a cleared notification lingers.
/// </summary>
public class BookmarkRefreshGuardTests
{
    [Fact]
    public void TheListenerAnswersARefreshRequestWhileBound()
    {
        var listener = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "TileNotificationListener.cs"));
        Assert.Contains("ActionRefreshNotifications", listener, StringComparison.Ordinal);
        Assert.Contains("RegisterReceiver(", listener, StringComparison.Ordinal);
        Assert.Contains("UnregisterReceiver(", listener, StringComparison.Ordinal);
        Assert.Contains("ReceiverFlags.NotExported", listener, StringComparison.Ordinal);
    }

    [Fact]
    public void HomeAsksOnResumeAndOnATimerAndStopsWhenPaused()
    {
        var home = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "HomeActivity.cs"));
        Assert.Contains("TileNotificationListener.ActionRefreshNotifications", home, StringComparison.Ordinal);
        Assert.Contains("BookmarkRefresh.IntervalMs", home, StringComparison.Ordinal);
        Assert.Contains("RemoveCallbacksAndMessages", home, StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".github")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
