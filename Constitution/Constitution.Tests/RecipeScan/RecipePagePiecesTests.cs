using Constitution.Domain.Recipes.Screens;

namespace Constitution.Tests.RecipeScan;

/// <summary>
/// Phase 2, release 1: recipe photos read badly because a whole page went over at the size Claude shrinks every image to, so a cookbook's small
/// print arrived a few pixels tall. A page now goes as two overlapping pieces along its long side, each at the size Claude reads in full, which
/// is twice the detail. A small photo goes whole, and nothing is ever enlarged.
/// </summary>
public class RecipePagePiecesTests
{
    [Fact]
    public void ASmallPhotoGoesWholeAtItsOwnSize()
    {
        var piece = Assert.Single(RecipePagePieces.Plan(900, 1200));

        Assert.Equal(new PagePiece(0, 0, 900, 1200, 900, 1200), piece);
    }

    [Fact]
    public void APortraitPageIsCutIntoATopAndABottomThatOverlap()
    {
        var pieces = RecipePagePieces.Plan(3000, 4000);

        Assert.Equal(2, pieces.Count);
        var (top, bottom) = (pieces[0], pieces[1]);
        Assert.Equal((0, 0, 3000), (top.X, top.Y, top.Width));
        Assert.Equal((0, 3000), (bottom.X, bottom.Width));
        Assert.Equal(4000, bottom.Y + bottom.Height);
        Assert.True(top.Height - bottom.Y >= 4000 * RecipePagePieces.Overlap, "the pieces must overlap so no line is cut in two");
    }

    [Fact]
    public void ALandscapePageIsCutIntoALeftAndARight()
    {
        var pieces = RecipePagePieces.Plan(4000, 3000);

        Assert.Equal(2, pieces.Count);
        Assert.Equal((0, 0, 3000), (pieces[0].X, pieces[0].Y, pieces[0].Height));
        Assert.Equal(4000, pieces[1].X + pieces[1].Width);
    }

    [Theory]
    [InlineData(3000, 4000)]
    [InlineData(4000, 3000)]
    [InlineData(1700, 9000)]
    [InlineData(3072, 4080)]
    public void EachPieceIsSentAtNoMoreThanClaudeReadsInFull(int width, int height)
    {
        foreach (var piece in RecipePagePieces.Plan(width, height))
        {
            Assert.True(Math.Max(piece.OutWidth, piece.OutHeight) <= RecipePagePieces.LongestSide);
            Assert.True((long)piece.OutWidth * piece.OutHeight <= RecipePagePieces.MostPixels);
            Assert.True(piece.OutWidth <= piece.Width && piece.OutHeight <= piece.Height, "a piece is never enlarged");
            Assert.InRange((double)piece.OutWidth / piece.OutHeight, (double)piece.Width / piece.Height * 0.98, (double)piece.Width / piece.Height * 1.02);
        }
    }

    [Fact]
    public void TwoPiecesCarryMoreOfThePageThanOneWould()
    {
        var pieces = RecipePagePieces.Plan(3000, 4000);

        Assert.True(pieces.Sum(piece => (long)piece.OutWidth * piece.OutHeight) > RecipePagePieces.MostPixels * 3 / 2);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    public void APhotoWithNoSizeHasNoPieces(int width, int height)
    {
        Assert.Empty(RecipePagePieces.Plan(width, height));
    }
}
