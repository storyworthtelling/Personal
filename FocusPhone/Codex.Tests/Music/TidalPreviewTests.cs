using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>TIDAL may play a short clip from inside a song instead of the song; Score has to notice and say so.</summary>
public class TidalPreviewTests
{
    [Theory]
    [InlineData("SUBSCRIPTION", TidalPreview.Plan)]
    [InlineData("PURCHASE", TidalPreview.Purchase)]
    [InlineData("HIGHER_ACCESS_TIER", TidalPreview.AccessTier)]
    [InlineData(null, TidalPreview.Unsaid)]
    [InlineData("SOMETHING_NEW", TidalPreview.Unsaid)]
    public void APreviewIsReadWithItsReason(string? reason, TidalPreview expected) =>
        Assert.Equal(expected, TidalPreviews.Read("PREVIEW", reason));

    [Theory]
    [InlineData("FULL")]
    [InlineData(null)]
    public void AWholeSongIsNoPreview(string? presentation) =>
        Assert.Null(TidalPreviews.Read(presentation, "SUBSCRIPTION"));

    [Fact]
    public void TheLogSaysAPreviewPlayedAndWhy()
    {
        Assert.Equal("TIDAL START played after 2 s, at 1 s of 214 s",
            TidalStartLine.Played(TimeSpan.FromSeconds(2), 1.4, 214, null));
        Assert.Equal("TIDAL START played after 2 s, at 1 s of an unknown length, a preview only (access-tier)",
            TidalStartLine.Played(TimeSpan.FromSeconds(2), 1.4, null, TidalPreview.AccessTier));
    }

    [Fact]
    public void EachReasonHasItsOwnSentence()
    {
        var bodies = Enum.GetValues<TidalPreview>().Select(preview => TidalPreviews.Notice(preview).Body).ToList();
        Assert.Equal(bodies.Count, bodies.Distinct().Count());
    }
}
