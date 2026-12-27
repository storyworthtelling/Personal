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

    [Fact]
    public void ALostNetworkIsARetry() =>
        Assert.Contains("ScanBudget.IsWorthRetrying(", LogLoopSource.File("FocusPhone/Score.Android/MusicScanWorker.cs"), StringComparison.Ordinal);
}
