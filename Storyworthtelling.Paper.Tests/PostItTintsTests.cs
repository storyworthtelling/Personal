using Storyworthtelling.Paper;
using Xunit;

namespace Storyworthtelling.Paper.Tests;

/// <summary>The suite's post-it tint (Index's D127 rule, shared so Foreword's notes are the same paper).</summary>
public class PostItTintsTests
{
    [Theory]
    [InlineData("#38734A")]
    [InlineData("#CA662D")]
    [InlineData("#0A5AA8")]
    public void ATintIsPaleAndKeepsItsHue(string source)
    {
        var tint = PostItTints.From(source);
        var (l, c, h) = Oklch.FromHex(tint);
        var (_, _, sourceHue) = Oklch.FromHex(source);

        Assert.InRange(l, PostItTints.Lightness - 0.012, PostItTints.Lightness + 0.012);
        Assert.True(c <= PostItTints.MaxChroma + 0.01, $"chroma {c}");
        // Clipping a pale colour into sRGB moves its hue a little (up to 14° for a saturated blue).
        Assert.True(Oklch.HueSeparation(h, sourceHue) < 16, $"hue {h} against {sourceHue}");
    }

    [Fact]
    public void NoColourIsTheYellowPostIt()
    {
        Assert.Equal(MaterialTokens.PostItHex, PostItTints.From(null));
        Assert.Equal(MaterialTokens.PostItHex, PostItTints.From("not a colour"));
    }

    [Fact]
    public void TheEdgeIsADeeperShadeOfTheSameTint()
    {
        var tint = PostItTints.From("#38734A");
        var (l, _, h) = Oklch.FromHex(tint);
        var (edgeL, _, edgeH) = Oklch.FromHex(PostItTints.Edge(tint));

        Assert.InRange(l - edgeL, 0.08, 0.12);
        Assert.True(Oklch.HueSeparation(h, edgeH) < 6);
    }
}
