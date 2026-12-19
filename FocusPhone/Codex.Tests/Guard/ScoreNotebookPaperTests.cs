using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Score is a notebook on score paper (the owner's approved boards, Dec 2026). Workout keeps its tempo dial
/// (owner's ruling: no tempo chart) but lies on the same paper as Playing, Music and Discover.
/// </summary>
public class ScoreNotebookPaperTests
{
    private static readonly string HeadPath = Path.Combine(RepoRoot(), "FocusPhone", "Score.Android");

    [Theory]
    [InlineData("PlayingArea.cs")]
    [InlineData("MusicArea.cs")]
    [InlineData("DiscoverArea.cs")]
    [InlineData("WorkoutArea.cs")]
    public void TheTabLiesOnScorePaper(string file)
    {
        var source = File.ReadAllText(Path.Combine(HeadPath, file));
        Assert.Contains("new ScorePaperGround(Host)", source);
    }

    [Fact]
    public void WorkoutKeepsItsDial()
    {
        var source = File.ReadAllText(Path.Combine(HeadPath, "WorkoutArea.cs"));
        Assert.Contains("new Dial(", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find the repository root (no CLAUDE.md above the test binaries).");
    }
}
