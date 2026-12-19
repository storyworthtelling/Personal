using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Plate's Darkroom is the developing tray (owner's approval of the mock-up, Dec 2026): one print in the tray, the rest
/// hanging on a line, the tray, line, pegs and safelight drawn in crayon. Camera and Scan stay as they were (owner's
/// ruling), so none of it reaches them.
/// </summary>
public class DarkroomTrayGuardTests
{
    private static readonly string HeadPath = Path.Combine(RepoRoot(), "FocusPhone", "Plate.Android");

    [Fact]
    public void TheDarkroomLaysOutTheTrayAndTheLine()
    {
        var source = File.ReadAllText(Path.Combine(HeadPath, "DarkroomArea.cs"));
        Assert.Contains("DarkroomTray.Lay(", source);
        Assert.Contains("new TrayView(Host)", source);
        Assert.Contains("new CordView(Host)", source);
        Assert.Contains("new PegView(Host)", source);
        Assert.Contains("new SafelightView(Host)", source);
        Assert.DoesNotContain("SquareFrame", source);
    }

    [Fact]
    public void TheTrayAndItsFurnitureAreDrawnInCrayon()
    {
        var source = File.ReadAllText(Path.Combine(HeadPath, "DarkroomTrayViews.cs"));
        Assert.Contains("MaterialPainters.Crayon(", source);
        Assert.DoesNotContain("MaterialPainters.Pencil(", source);
    }

    [Theory]
    [InlineData("CameraArea.cs")]
    [InlineData("ScanArea.cs")]
    public void CameraAndScanStayAsTheyWere(string file)
    {
        var source = File.ReadAllText(Path.Combine(HeadPath, file));
        Assert.DoesNotContain("TrayView", source);
        Assert.DoesNotContain("CordView", source);
        Assert.DoesNotContain("PegView", source);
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
