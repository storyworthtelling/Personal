using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// Thinning a long series (P14 D3): at most the limit, evenly through the session, the first and the last always kept,
/// the order never changed, and a series already short enough left exactly as it was.
/// </summary>
public class SeriesThinningTests
{
    [Fact]
    public void AShortSeriesIsLeftAlone()
    {
        int[] points = [1, 2, 3];

        Assert.Same(points, SeriesThinning.Thin(points, 3));
    }

    [Fact]
    public void ALongSeriesKeepsItsEndsAndItsOrder()
    {
        var points = Enumerable.Range(0, 21_601).ToList();

        var thinned = SeriesThinning.Thin(points, 1440);

        Assert.Equal(1440, thinned.Count);
        Assert.Equal(0, thinned[0]);
        Assert.Equal(21_600, thinned[^1]);
        Assert.True(thinned.Zip(thinned.Skip(1)).All(pair => pair.First < pair.Second));
    }

    [Fact]
    public void ThePointsKeptAreEvenlySpread()
    {
        var thinned = SeriesThinning.Thin(Enumerable.Range(0, 101).ToList(), 11);

        Assert.Equal([0, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100], thinned);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void ALimitTooSmallToKeepBothEndsIsRefused(int most)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SeriesThinning.Thin([1, 2, 3], most));
    }
}
