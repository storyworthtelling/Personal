using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// The small square of art (A55, P14 C2): cut from the middle, never enlarged, at most 192 pixels a side, smaller sides tried
/// in turn, decoded no larger than it needs, and no more than one art message's bytes.
/// </summary>
public class ArtFitTests
{
    [Theory]
    [InlineData(1000, 1000, 0, 0, 1000)]
    [InlineData(1600, 900, 350, 0, 900)]
    [InlineData(600, 800, 0, 100, 600)]
    [InlineData(1, 1, 0, 0, 1)]
    public void TheSquareIsCutFromTheMiddle(int width, int height, int left, int top, int side)
    {
        Assert.Equal((left, top, side), ArtFit.Square(width, height));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    [InlineData(-5, 10)]
    public void NoPictureIsNoSquare(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ArtFit.Square(width, height));
    }

    [Fact]
    public void TheSidesStartAtTheFittedOneAndHalve()
    {
        Assert.Equal([192, 96, 48], ArtFit.Sides(3000));
        Assert.Equal([150, 75], ArtFit.Sides(150));
        Assert.Equal([40], ArtFit.Sides(40));
    }

    [Theory]
    [InlineData(3000, 3000, 8)]
    [InlineData(400, 400, 2)]
    [InlineData(383, 383, 1)]
    [InlineData(192, 192, 1)]
    [InlineData(4000, 1000, 4)]
    public void ItIsDecodedNoLargerThanItNeeds(int width, int height, int sample)
    {
        Assert.Equal(sample, ArtFit.SampleFor(width, height));
    }

    [Fact]
    public void ItFitsOneArtMessage()
    {
        Assert.True(ArtFit.Fits(WaveLimits.ArtBytes));
        Assert.False(ArtFit.Fits(WaveLimits.ArtBytes + 1));
        Assert.False(ArtFit.Fits(0));
        Assert.Equal([80, 70, 60, 50, 40], ArtFit.Qualities);
    }
}
