using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Dismissing an action card put each view it had hidden from TalkBack back as it was. A tap on a row can fold the
/// dog-ear away first, and a view whose Java object is released has a zero handle, so touching its managed peer
/// threw ObjectDisposedException, unhandled. The card cannot run here, so this reads the source.
/// </summary>
public class ActionCardDismissGuardTests
{
    [Fact]
    public void DismissSkipsViewsThatHaveBeenReleased()
    {
        var source = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Codex.Ui.Android", "ActionCard.cs"));
        var start = source.IndexOf("public static void Dismiss(FrameLayout host)", StringComparison.Ordinal);

        Assert.True(start >= 0);
        var end = source.IndexOf("Hidden.Remove(host)", start, StringComparison.Ordinal);
        Assert.True(end > start);
        var restore = source[start..end];

        Assert.Contains("view.Handle != IntPtr.Zero", restore);
        Assert.True(
            restore.IndexOf("view.Handle != IntPtr.Zero", StringComparison.Ordinal)
            < restore.IndexOf("view.ImportantForAccessibility = was", StringComparison.Ordinal),
            "the handle check has to come before the view is touched");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
