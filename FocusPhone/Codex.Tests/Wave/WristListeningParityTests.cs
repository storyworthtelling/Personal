using System.Text.RegularExpressions;
using Codex.Domain.Music;
using Watch.Domain.Wave;
using Xunit;

namespace Codex.Tests.Wave;

/// <summary>
/// The wrist counts a play as the phone does (P14 C3, W-6.1.8): Wave's recorder keeps Score's completion and skip fractions and
/// its end window, so a track finished on the watch counts as it would on the phone. Watch.Domain cannot reach Codex.Domain, so
/// the numbers are held equal here, the recorder's private window by its source.
/// </summary>
public class WristListeningParityTests
{
    [Fact]
    public void TheFractionsAreScores()
    {
        Assert.Equal(SignalDeriver.CompletionFraction, WristListening.CompletionFraction);
        Assert.Equal(SignalDeriver.SkipFraction, WristListening.SkipFraction);
    }

    [Fact]
    public void TheEndWindowIsTheRecorders()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Directory.Packages.props")))
        {
            root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("No repository root above the tests.");
        }
        var source = File.ReadAllText(Path.Combine(root, "FocusPhone", "Codex.Domain", "Music", "MusicListeningRecorder.cs"));
        var match = Regex.Match(source, @"EndWindow = TimeSpan\.FromSeconds\((?<seconds>\d+)\)");

        Assert.True(match.Success, "MusicListeningRecorder's EndWindow isn't set in seconds.");
        Assert.Equal(TimeSpan.FromSeconds(int.Parse(match.Groups["seconds"].Value)), WristListening.EndWindow);
    }
}
