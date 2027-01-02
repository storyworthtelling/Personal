using Xunit;

namespace Codex.Tests.Guard;

/// <summary>The scan's clock starts before it lists Drive, a batch can't outlast it, and a lost network retries.</summary>
public class MusicScanBudgetGuardTests
{
    [Fact]
    public void TheClockStartsBeforeTheListing()
    {
        var scanner = LogLoopSource.File("FocusPhone/Score.Android/MusicScanner.cs");
        var clock = scanner.IndexOf("Stopwatch.StartNew()", StringComparison.Ordinal);

        Assert.True(clock >= 0 && clock < scanner.IndexOf("ListAudioRecursiveAsync(", StringComparison.Ordinal));
        Assert.Contains("ForNextBatch(", scanner, StringComparison.Ordinal);
    }

    // Either one alone kept a large library's scan from ever finishing.
    [Fact]
    public void AnUnreadableFileIsLetBeAndALongOneHoldsNothingUp()
    {
        var scanner = LogLoopSource.File("FocusPhone/Score.Android/MusicScanner.cs");

        Assert.Contains("SaveTrouble(", scanner, StringComparison.Ordinal);
        Assert.Contains(", letBe)", scanner, StringComparison.Ordinal);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(scanner, @"hiddenTrackPass\.Value\.RunAsync\("));
        Assert.True(scanner.IndexOf("BeginLook(", StringComparison.Ordinal) < scanner.IndexOf("hiddenTrackPass.Value.RunAsync(", StringComparison.Ordinal));
    }

    [Fact]
    public void ALostNetworkIsARetry() =>
        Assert.Contains("ScanBudget.IsWorthRetrying(", LogLoopSource.File("FocusPhone/Score.Android/MusicScanWorker.cs"), StringComparison.Ordinal);
}
