using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

/// <summary>The part of a score's first page shown on the board's sheet: from its first ink to a gap between two lines of music.</summary>
public class OpeningCropTests
{
    [Fact]
    public void ItRunsFromTheFirstInkToAGapBetweenTwoLines()
    {
        // A title at 10, then lines of music at 30 to 40, 50 to 60, 70 to 80 and 90 to 98.
        var ink = Rows((10, 13), (30, 40), (50, 60), (70, 80), (90, 98));
        Assert.Equal((8, 65), OpeningCrop.Of(ink));
    }

    [Fact]
    public void AShortPageIsShownWhole()
    {
        Assert.Equal((8, 42), OpeningCrop.Of(Rows((10, 13), (30, 40))));
        Assert.Equal((0, 100), OpeningCrop.Of(new bool[100]));
        Assert.Equal((0, 100), OpeningCrop.Of(Enumerable.Repeat(true, 100).ToArray())); // no gap to cut at
    }

    private static bool[] Rows(params (int From, int Until)[] inked)
    {
        var rows = new bool[100];
        foreach (var (from, until) in inked)
        {
            Array.Fill(rows, true, from, until - from);
        }
        return rows;
    }
}
