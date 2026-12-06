using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Tests.Guard;

/// <summary>
/// The Retry now tap declares a 30 second window. The act inside it is the retry itself (clear the stall, kick the
/// pipeline); redrawing the desk, which awaits network voice composes, is not part of it. When the desk refresh sat
/// inside the declared act, a slow compose outlasted the window and the log loop read a working tap as an action
/// with no result.
/// </summary>
public class RetryActionIsNotHeldByTheDeskTests
{
    private static string MainPageSource() =>
        File.ReadAllText(Path.Combine(FolioInvariantsTests.RepoRoot(), "Storyboarder", "Folio.Android", "Pages", "MainPage.xaml.cs"));

    private static string BodyOf(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} is missing");
        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source[open..(i + 1)];
        }

        throw new InvalidOperationException($"{signature} has no closing brace");
    }

    [Fact]
    public void TheDeclaredRetryActDoesNotAwaitTheDeskRefresh()
    {
        var body = BodyOf(MainPageSource(), "private async Task RetryProjectNow(");
        Assert.DoesNotContain("RefreshAsync", body);
        Assert.DoesNotContain("ShowVoicedLinesAsync", body);
    }

    [Fact]
    public void TheDeskIsRefreshedAfterTheActionHasReported()
    {
        var body = BodyOf(MainPageSource(), "private async Task RetryProject(");
        var run = body.IndexOf("RunAsync", StringComparison.Ordinal);
        var refresh = body.IndexOf("RefreshAsync", StringComparison.Ordinal);
        Assert.True(run >= 0, "RetryProject should run the declared action");
        Assert.True(refresh > run, "RetryProject should refresh the desk after the action has reported");
    }
}
