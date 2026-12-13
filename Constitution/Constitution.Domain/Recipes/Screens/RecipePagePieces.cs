namespace Constitution.Domain.Recipes.Screens;

/// <summary>
/// One piece of a page photograph: the part of the upright photo it covers (<see cref="X"/>, <see cref="Y"/>, <see cref="Width"/>, <see cref="Height"/>,
/// in the photo's own pixels) and the size it is sent at (<see cref="OutWidth"/> by <see cref="OutHeight"/>), never larger than the part it covers.
/// </summary>
public sealed record PagePiece(int X, int Y, int Width, int Height, int OutWidth, int OutHeight);

/// <summary>
/// How a recipe page's photograph is cut before it leaves the phone (Phase 2, release 1). Claude reads an image at no more than about 1.15 megapixels
/// with its long side at most 1,568, shrinking anything larger, so a whole cookbook page sent at once reached it with its small print a few pixels tall.
/// A page whose long side is past that is cut into two pieces along it (top and bottom, or left and right), overlapping by <see cref="Overlap"/> of its
/// length so no line is cut in two, and each piece is sent at the most Claude reads in full: twice the detail. A small photo goes whole. Pure.
/// </summary>
public static class RecipePagePieces
{
    /// <summary>The longest side Claude reads without shrinking.</summary>
    public const int LongestSide = 1568;

    /// <summary>The most pixels Claude reads without shrinking.</summary>
    public const long MostPixels = 1_150_000;

    /// <summary>How much of the page's long side both pieces show.</summary>
    public const double Overlap = 0.12;

    public static IReadOnlyList<PagePiece> Plan(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return [];
        }

        if (Math.Max(width, height) <= LongestSide)
        {
            return [Piece(0, 0, width, height)];
        }

        var tall = height >= width;
        var length = tall ? height : width;
        var span = Math.Min(length, (int)Math.Ceiling(length * (0.5 + (Overlap / 2))));
        var second = length - span;
        return tall
            ? [Piece(0, 0, width, span), Piece(0, second, width, span)]
            : [Piece(0, 0, span, height), Piece(second, 0, span, height)];
    }

    private static PagePiece Piece(int x, int y, int width, int height)
    {
        var scale = Math.Min(1.0, Math.Min((double)LongestSide / Math.Max(width, height), Math.Sqrt((double)MostPixels / ((long)width * height))));
        var outWidth = Math.Max(1, (int)Math.Floor(width * scale));
        var outHeight = Math.Max(1, (int)Math.Floor(height * scale));
        return new PagePiece(x, y, width, height, outWidth, outHeight);
    }
}

/// <summary>
/// One page of a recipe as it leaves the phone: its pieces in reading order (<see cref="RecipePagePieces"/>), each a re-encoded JPEG. A photo sent whole is
/// a page of one piece, which is what a bare JPEG converts to.
/// </summary>
public sealed record RecipePage(IReadOnlyList<byte[]> Pieces)
{
    public static implicit operator RecipePage(byte[] whole) => new([whole]);
}
