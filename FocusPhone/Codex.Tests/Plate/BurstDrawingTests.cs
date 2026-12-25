using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>The grease pencil on a burst: rings round faces, boxes round ringed frames, crosses over the passed-over.</summary>
public class BurstDrawingTests
{
    [Fact]
    public void ARingGoesRoundTheFaceAndOvershootsWhereItCloses()
    {
        var box = new FaceBox(0.4f, 0.2f, 0.2f, 0.25f);
        var ring = Assert.Single(BurstDrawing.Ring(box, 200, 200, 3));
        Assert.True(ring.Points.Count > 24);
        Assert.All(ring.Points, point =>
        {
            Assert.InRange(point.X, 50f, 150f);
            Assert.InRange(point.Y, 10f, 110f);
        });
        Assert.Equal(ring.Points, BurstDrawing.Ring(box, 200, 200, 3)[0].Points);
    }

    [Fact]
    public void AStripFrameIsBoxedOrCrossedWithinItself()
    {
        Assert.All(BurstDrawing.Picked(60, 9).Concat(BurstDrawing.Cross(60, 9)).SelectMany(stroke => stroke.Points), point =>
        {
            Assert.InRange(point.X, 0f, 60f);
            Assert.InRange(point.Y, 0f, 60f);
        });
        Assert.Equal(2, BurstDrawing.Cross(60, 9).Count);
    }
}
