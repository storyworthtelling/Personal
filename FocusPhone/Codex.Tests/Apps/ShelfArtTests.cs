using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Apps;

/// <summary>
/// The painted mantel clock and bookends (Phase 2, release 1, owner's approved mock-up): each keeps the
/// shape it was painted in and stands on its ledge, never stretched into a box.
/// </summary>
public class ShelfArtTests
{
    private static readonly ShelfMetrics M = ShelfMetrics.Default;

    [Fact]
    public void TheClockKeepsItsShapeAndStandsOnTheLedge()
    {
        var slot = new LayoutRect(100f, 50f, 276f, 226f);

        var art = MantelClockArt.Fit(slot);

        Assert.Equal(slot.Bottom, art.Bottom, 3);
        Assert.Equal(slot.Height, art.Height, 3);
        Assert.Equal(MantelClockArt.Aspect, art.Width / art.Height, 3);
        Assert.Equal((slot.Left + slot.Right) / 2f, (art.Left + art.Right) / 2f, 3);
    }

    [Fact]
    public void ANarrowSlotShrinksTheClockRatherThanSqueezingIt()
    {
        var slot = new LayoutRect(0f, 0f, 60f, 200f);

        var art = MantelClockArt.Fit(slot);

        Assert.True(art.Width <= slot.Width + 0.001f);
        Assert.Equal(MantelClockArt.Aspect, art.Width / art.Height, 3);
        Assert.Equal(slot.Bottom, art.Bottom, 3);
    }

    [Fact]
    public void TheHandsTurnAboutThePaintedDial()
    {
        var art = new LayoutRect(10f, 20f, 10f + 346f, 20f + 480f);

        var dial = MantelClockArt.Dial(art);

        Assert.Equal(10f + 346f * MantelClockArt.DialCentreX, dial.CentreX, 3);
        Assert.Equal(20f + 480f * MantelClockArt.DialCentreY, dial.CentreY, 3);
        Assert.Equal(480f * MantelClockArt.DialRadius, dial.Radius, 3);
    }

    [Fact]
    public void EveryBuiltInShelfHasAPaintedBookend()
    {
        var missing = CategoryCatalog.Seed().Categories
            .Where(category => PaintedBookends.For(category.Glyph) is null)
            .Select(category => category.Id)
            .ToList();

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("path:M10 10 L90 10 L50 90 Z")]
    [InlineData("mono:Ga")]
    [InlineData("")]
    [InlineData(null)]
    public void AShelfTheOwnerAddedHasNoShippedPainting(string? glyph)
    {
        Assert.Null(PaintedBookends.For(glyph));
    }

    [Fact]
    public void APaintedBookendIsAsWideAsItsShapeAtTheBracesHeight()
    {
        var painted = PaintedBookends.For("folder_food")!.Value;

        var width = PaintedBookends.Width("folder_food", M);

        Assert.Equal(M.SpineHeight * M.BookendWallHeightRatio * painted.Aspect, width, 3);
    }

    [Fact]
    public void ADrawnBookendKeepsTheWallAndStatueWidth()
    {
        Assert.Equal(M.BookendWallWidth + M.BookendStatueWidth, PaintedBookends.Width("mono:Ga", M), 3);
    }

    [Fact]
    public void ThePaintedBookendHoldsTheBooksAndTheyStartAfterIt()
    {
        var books = Enumerable.Range(0, 4).Select(i => new ShelfEntry("com.app" + i)).ToList();
        var scene = BookshelfLayout.Build(400f, M,
            [new ShelfSpec(ShelfFace.SpineOut, books, BookendGlyph: "folder_travel", BookendName: "Travel")]);

        var shelf = scene.Shelves[0];
        var bookend = shelf.Bookend!.Value;

        Assert.Equal(PaintedBookends.Width("folder_travel", M), bookend.Width, 3);
        Assert.True(shelf.Items[0].Rect.Left >= bookend.Right);
        Assert.Equal(shelf.Ledge.Top, bookend.Bottom, 3);
    }

    [Fact]
    public void AGlyphIsScaledTheSameBothWaysAndStandsOnTheShelf()
    {
        // A wide, short glyph high in its box: it must not be stretched to fill a tall area, and its own
        // lowest point, not the box's, must meet the shelf.
        var points = new[] { (10f, 20f), (90f, 20f), (90f, 40f), (10f, 40f) };
        var area = new LayoutRect(0f, 0f, 40f, 60f);

        var fit = GlyphFit.Into(points, area);

        var (left, top) = fit.Map(10f, 20f);
        var (right, bottom) = fit.Map(90f, 40f);
        Assert.Equal(area.Bottom, bottom, 3);
        Assert.Equal((right - left) / (bottom - top), 80f / 20f, 3);
        Assert.True(left >= area.Left - 0.001f && right <= area.Right + 0.001f);
        Assert.Equal((area.Left + area.Right) / 2f, (left + right) / 2f, 3);
    }
}
