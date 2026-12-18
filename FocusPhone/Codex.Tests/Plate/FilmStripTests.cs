using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// A video's tile wears pencilled film-strip edges (owner's choice B, Dec 2026): a dark strip down each side with paper
/// holes punched in it. The holes are laid out here, so every tile, whatever its size, is a strip of whole holes.
/// </summary>
public class FilmStripTests
{
    [Fact]
    public void EveryHoleSitsInsideTheTile()
    {
        var holes = FilmStrip.Holes(heightDp: 104);

        Assert.NotEmpty(holes);
        Assert.All(holes, hole => Assert.InRange(hole.TopDp, 0f, 104f - FilmStrip.HoleDp));
    }

    [Fact]
    public void TheHolesAreEvenlySpacedAndCentredTopToBottom()
    {
        var holes = FilmStrip.Holes(heightDp: 104);

        var gaps = holes.Zip(holes.Skip(1), (a, b) => b.TopDp - a.TopDp).Distinct().ToList();
        Assert.Single(gaps);
        var above = holes[0].TopDp;
        var below = 104 - (holes[^1].TopDp + FilmStrip.HoleDp);
        Assert.Equal(above, below, precision: 3);
    }

    [Fact]
    public void ABiggerTileHasMoreHoles() =>
        Assert.True(FilmStrip.Holes(220).Count > FilmStrip.Holes(104).Count);

    [Fact]
    public void ATileTooSmallForAHoleHasNone() => Assert.Empty(FilmStrip.Holes(2));

    [Fact]
    public void TheStripIsNarrowerThanAFifthOfASmallTile() =>
        Assert.True(FilmStrip.WidthDp * 5 < 104);
}
