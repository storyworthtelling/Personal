using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The twine round a bundle (the owner's approved mock-up, Dec 2026): a thin string across the bundle in place of the
/// tape band, knotted off-centre, wandering a little as string does, never the same on every bundle.
/// </summary>
public class TwineTests
{
    [Fact]
    public void TheStringRunsPastBothEdgesOfTheBundle()
    {
        var points = Twine.Path(width: 300, key: "Sam");

        Assert.True(points[0].X < 0);
        Assert.True(points[^1].X > 300);
    }

    [Fact]
    public void ItWandersOnlyALittleEitherSideOfItsLine()
    {
        var points = Twine.Path(width: 300, key: "Sam");

        Assert.All(points, point => Assert.InRange(point.Y, -Twine.MostWander, Twine.MostWander));
        Assert.Contains(points, point => Math.Abs(point.Y) > 0.1f); // not ruled straight
    }

    [Fact]
    public void TheKnotIsTiedOffCentreOnTheString()
    {
        var knot = Twine.Knot(width: 300, key: "Sam");

        Assert.InRange(knot, 300 * 0.55f, 300 * 0.8f);
    }

    [Fact]
    public void EachBundleIsTiedItsOwnWayButTheSameEveryTime()
    {
        Assert.Equal(Twine.Knot(300, "Sam"), Twine.Knot(300, "Sam"));
        Assert.NotEqual(Twine.Knot(300, "Sam"), Twine.Knot(300, "Robin Hale"));
    }
}
