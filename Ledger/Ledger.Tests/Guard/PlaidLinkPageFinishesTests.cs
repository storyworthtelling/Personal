using Xunit;

namespace Index.Tests.Guard;

/// <summary>
/// Log loop, week of 2026-12-20: back from Chrome, the page began checking for a finished bank connection, Chrome was
/// opened again two seconds later, and the check failed in the background with no network, ending the attempt with
/// "Couldn't finish connecting". Reopening Chrome now stops the check (it runs again on the way back), a check that
/// meets no network waits for the next return instead of failing, and the log says how Plaid's session went.
/// The page is head code, so this reads its source.
/// </summary>
public class PlaidLinkPageFinishesTests
{
    private static string Source()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CLAUDE.md")))
        {
            root = Path.GetDirectoryName(root);
        }
        return File.ReadAllText(Path.Combine(root!, "Ledger", "Ledger.Android", "Pages", "PlaidLinkPage.xaml.cs"));
    }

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
    public void OpeningChromeStopsACheckInFlight()
    {
        Assert.Contains("checking?.Cancel()", BodyOf(Source(), "private void OpenHostedLink("));
    }

    [Fact]
    public void TheCheckIsCancellableAndAQuietNetworkFailureDoesNotEndTheAttempt()
    {
        var body = BodyOf(Source(), "private async Task TryFinishAsync(");
        Assert.Contains("checking.Token", body);
        Assert.Contains("catch (OperationCanceledException)", body);
        Assert.Contains("NetworkFailure.IsTransient(", body);
    }

    [Fact]
    public void AnUnfinishedCheckLogsHowPlaidsSessionWent()
    {
        Assert.Contains("LogLinkProgressAsync()", BodyOf(Source(), "private async Task TryFinishAsync("));
        var log = BodyOf(Source(), "private async Task LogLinkProgressAsync(");
        Assert.Contains("ReadLinkProgressAsync(", log);
        Assert.Contains("Connect: Plaid session", log);
    }
}
