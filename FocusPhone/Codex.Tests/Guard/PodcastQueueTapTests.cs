using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// A tap on an episode in the podcast queue starts playback, but the tap watch judged it by what changed on the
/// screen and called it dead, while the music library's own play is declared and judged by the player's answer.
/// The queue's play is declared the same way: succeeded once playback is started, failed with its reason when it
/// cannot start. Score cannot run here, so this reads the source.
/// </summary>
public class PodcastQueueTapTests
{
    [Fact]
    public void PlayingTheQueueIsADeclaredPlayThatReportsItsOutcome()
    {
        var source = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Score.Android", "PodcastsArea.cs"));
        var start = source.IndexOf("private void PlayQueue(string startId)", StringComparison.Ordinal);
        Assert.True(start >= 0);
        var end = source.IndexOf("public const string FeedIdExtraKey", start, StringComparison.Ordinal);
        Assert.True(end > start);
        var body = source[start..end];

        Assert.Contains("TapWatch.Action(ScoreKeyActions.Play", body);
        Assert.Contains("playing.Succeeded()", body);
        Assert.Contains("playing.Failed(", body);
        Assert.True(
            body.IndexOf("playback.Start(", StringComparison.Ordinal)
            < body.IndexOf("playing.Succeeded()", StringComparison.Ordinal),
            "the play succeeds only once playback has been started");
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
