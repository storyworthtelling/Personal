using Xunit;

namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// An APK of tens of megabytes was fetched under the time limit meant for a small request, so a slow network cut it off at
/// 100 seconds, and Settings showed .NET's own name for the message instead of words (log loop, week of 2026-12-27).
/// </summary>
public class ApkDownloadTests
{
    private static readonly string[] Updaters =
    [
        Path.Combine("FocusPhone", "Flyleaf.Android", "UpdateService.cs"),
        Path.Combine("FocusPhone", "Score.Android", "ScoreUpdateService.cs"),
    ];

    [Fact]
    public void AnApkHasMinutesToArriveButFewerThanAWorkerDoes() =>
        Assert.InRange(ApkDownload.Timeout, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(9));

    [Fact]
    public void EveryDownloadHasTheApksOwnLimit()
    {
        foreach (var file in Updaters)
        {
            var source = Read(file);
            var download = source[source.IndexOf("static async Task DownloadAsync(", StringComparison.Ordinal)..];
            Assert.Contains("HeadHttp.WithTimeout(ApkDownload.Timeout)", download[..download.IndexOf("CopyToAsync", StringComparison.Ordinal)], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AFailureIsKeptInWordsAPersonCanRead()
    {
        foreach (var file in Updaters)
        {
            var source = Read(file);
            Assert.DoesNotMatch(@"InstallOutcome\.Failed,\s*\w+\.Message", source);
            Assert.DoesNotMatch(@"FetchFailed\(\w+\.Message\)", source);
            Assert.Contains("PlainError.Describe(", source, StringComparison.Ordinal);
        }
    }

    private static string Read(string file)
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CLAUDE.md")))
        {
            root = Path.GetDirectoryName(root);
        }
        return File.ReadAllText(Path.Combine(root!, file));
    }
}
