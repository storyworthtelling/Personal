using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>What Score hears to make a chart is held in memory and never written down (owner's ruling, Dec 2026).</summary>
public class ChartGuardTests
{
    [Theory]
    [InlineData("ChartJob.cs")]
    [InlineData("DriveSound.cs")]
    [InlineData("AudioDecoder.cs")]
    [InlineData("TfLiteNoteModel.cs")]
    public void TheSoundIsNeverSaved(string file)
    {
        var source = LogLoopSource.File("FocusPhone/Score.Android/" + file);
        Assert.DoesNotMatch(new Regex(@"\bFile\.(Write|Create|Open|Append)|FileStream|FileOutputStream|StreamWriter|CacheDir|FilesDir|MediaRecorder"), source);
    }

    /// <summary>A chart opened from Music goes back there, so tapping Playing's own tab must stop once the tab has turned.</summary>
    [Fact]
    public void ComingUpALevelStopsWhenTheTabTurns() =>
        Assert.Contains("while (Active == area && area.GoBack())", LogLoopSource.File("FocusPhone/Score.Android/ScoreActivity.cs"), StringComparison.Ordinal);
}
