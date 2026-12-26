using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>What Score hears to make a chart is held in memory and never written down (owner's ruling, Dec 2026).</summary>
public class ChartGuardTests
{
    [Theory]
    [InlineData("ChartJob.cs")]
    [InlineData("ChartListening.cs")]
    [InlineData("DriveSound.cs")]
    [InlineData("AudioDecoder.cs")]
    [InlineData("TfLiteNoteModel.cs")]
    public void TheSoundIsNeverSaved(string file)
    {
        var source = LogLoopSource.File("FocusPhone/Score.Android/" + file);
        Assert.DoesNotMatch(new Regex(@"\bFile\.(Write|Create|Open|Append)|FileStream|FileOutputStream|StreamWriter|CacheDir|FilesDir|MediaRecorder"), source);
    }

    /// <summary>The microphone is Score's only while a song is being charted, and leaving Score lets go of it.</summary>
    [Fact]
    public void OnlyAChartOpensTheMicrophone()
    {
        var opens = LogLoopSource.Sources("FocusPhone/Score.Android")
            .Where(file => file.Text.Contains("new AudioRecord(", StringComparison.Ordinal)).Select(file => Path.GetFileName(file.Path));
        Assert.Equal(["ChartListening.cs"], opens);
        Assert.Matches(new Regex(@"public void Pause\(\)\s*\{\s*listening\.Left\(\);"), LogLoopSource.File("FocusPhone/Score.Android/ChartPage.cs"));
    }

    /// <summary>A chart opened from Music goes back there, so tapping Playing's own tab must stop once the tab has turned.</summary>
    [Fact]
    public void ComingUpALevelStopsWhenTheTabTurns() =>
        Assert.Contains("while (Active == area && area.GoBack())", LogLoopSource.File("FocusPhone/Score.Android/ScoreActivity.cs"), StringComparison.Ordinal);

    /// <summary>The clock that follows the song by the beat stops when Score goes to the back, on both pages that use it.</summary>
    [Theory]
    [InlineData("ChartPage.cs", "beat")]
    [InlineData("PlayingArea.cs", "clock")]
    public void FollowingStopsWhenScoreIsLeft(string file, string clock)
    {
        var source = LogLoopSource.File("FocusPhone/Score.Android/" + file);
        Assert.Matches(new Regex($@"public (override )?void Pause\(\)\s*\{{[^}}]*{clock}\.Hold\(\);"), source);
        Assert.Matches(new Regex($@"public (override )?void Resume\([^)]*\)\s*\{{[^}}]*{clock}\.Go\(\);"), source);
    }
}
