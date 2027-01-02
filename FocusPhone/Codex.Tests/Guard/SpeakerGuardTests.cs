using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>Score's half of the speakers in the house, read by content, so it runs with no Android workload.</summary>
public class SpeakerGuardTests
{
    private const string Folder = "FocusPhone/Score.Android/Casting";

    private static string Code(string file) => Regex.Replace(LogLoopSource.File($"{Folder}/{file}"), @"///.*|//.*", string.Empty);

    // A speaker that goes away leaves the song waiting here. The phone in a pocket never bursts into sound.
    [Fact]
    public void NothingStartsOutOfThePhoneBecauseASpeakerWentAway()
    {
        var speakers = Code("Speakers.cs");

        foreach (var end in new[] { "OnEnded", "OnIdle" })
        {
            var body = speakers[speakers.IndexOf($"private static void {end}(", StringComparison.Ordinal)..];
            Assert.Contains("Leave(play: false,", body[..body.IndexOf("\n    }", StringComparison.Ordinal)], StringComparison.Ordinal);
        }
        Assert.Contains("Play = play && now.Play", Code("PlaybackService.Speakers.cs"), StringComparison.Ordinal);
    }

    // Score only casts (the owner's ruling, Jan 2027): routines and times are the home app's.
    [Fact]
    public void ScoreStartsNoSpeakerByItself()
    {
        var starts = LogLoopSource.Sources("FocusPhone/Score.Android")
            .Where(source => Regex.IsMatch(source.Text, @"\bSpeakers\.PlayOn\(")).Select(source => Path.GetFileName(source.Path));

        Assert.Equal(["SpeakerCards.cs"], starts);
    }

    // The rooms are the household's: a log line says what kind of thing it was.
    [Fact]
    public void NoRoomOrSongIsWrittenDown()
    {
        var lines = LogLoopSource.Sources(Folder)
            .SelectMany(source => Regex.Matches(source.Text, @"HeadLog\.\w+\(([^;]*);").Select(match => match.Groups[1].Value)).ToList();

        Assert.NotEmpty(lines);
        Assert.All(lines, line => Assert.DoesNotMatch(@"\.(Name|Title|Host|Address)\b|\.Message", line));
    }
}
