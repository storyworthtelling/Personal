using System.Text.RegularExpressions;
using Xunit;

namespace Folio.Tests.Guard;

/// <summary>
/// Repaint the cover on the desk asked Claude for the jacket's brief from the UI thread. The reply was read whole,
/// then the streamed response was closed where the await had resumed, the UI thread, and closing it read the rest of
/// the body off the network, which Android refuses on the main thread. So the repaint failed every time from the
/// desk while the pipeline's own jacket, painted on the worker's thread, worked (log loop, week of 2026-12-20).
/// </summary>
public class RepaintLeavesTheMainThreadTests
{
    private static string Read(params string[] parts) =>
        File.ReadAllText(Path.Combine([FolioInvariantsTests.RepoRoot(), "Storyboarder", .. parts]));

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
    public void TheDeskPaintsTheJacketOffTheUiThread()
    {
        var body = BodyOf(Read("Folio.Android", "Pages", "MainPage.xaml.cs"), "private async Task RepaintCover(");
        var run = body.IndexOf("Task.Run(", StringComparison.Ordinal);
        var painter = body.IndexOf("JacketPainter(", StringComparison.Ordinal);
        Assert.True(run >= 0, "RepaintCover does not leave the UI thread");
        Assert.True(painter > run, "RepaintCover reaches JacketPainter before it leaves the UI thread");
    }

    [Theory]
    [InlineData("private static async Task<string> ReadStreamedText(")]
    public void TheStreamedReadNeverResumesOnTheCallersThread(string signature)
    {
        var body = BodyOf(Read("Folio.Infrastructure", "External", "ClaudeAnalysisClient.cs"), signature);
        var awaits = Regex.Matches(body, @"await\s+(using\s+var\s+\w+\s*=\s*)?[^;]*;");
        Assert.NotEmpty(awaits);
        Assert.All(awaits, match => Assert.Contains("ConfigureAwait(false)", match.Value));
    }
}
