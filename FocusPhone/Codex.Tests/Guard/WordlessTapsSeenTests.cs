using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Two working buttons were logged as dead: Copy, whose new word redraws without a layout pass when the button shares the
/// bar's width, and −30s on the now-playing bar, which shows no position. Each tells the tap watch itself (log loop, week of
/// 2026-12-27).
/// </summary>
public class WordlessTapsSeenTests
{
    [Theory]
    [InlineData("CrashViewerActivity.cs")]
    [InlineData("LoopDiagnosticsActivity.cs")]
    public void CopyTellsTheWatch(string file) =>
        Assert.Matches(new Regex(@"Text = ""Copied"";\s*(//[^\n]*\n\s*)*TapWatch\.Status\(\);"), LogLoopSource.File($"FocusPhone/Codex.Ui.Android/Diagnostics/{file}"));

    // Only a skip that reached a player: one with nothing to skip in really did nothing.
    [Fact]
    public void ASkipThatReachedThePlayerTellsTheWatch()
    {
        var source = LogLoopSource.File("FocusPhone/Score.Android/ScorePlayback.cs");
        var start = source.IndexOf("private void SkipBy(", StringComparison.Ordinal);
        Assert.True(start >= 0, "SkipBy is gone.");
        var body = source[start..source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];

        var none = body.IndexOf("return;", StringComparison.Ordinal);
        var seek = body.IndexOf("SeekTo(", StringComparison.Ordinal);
        var told = body.IndexOf("TapWatch.Status()", StringComparison.Ordinal);
        Assert.True(none >= 0 && none < seek && seek < told);
    }
}
