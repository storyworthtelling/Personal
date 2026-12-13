using Android.Graphics;
using Constitution.Domain.Recipes.Screens;

namespace Constitution.MealsTab;

/// <summary>
/// Reads a recipe page's photograph the way it leaves the phone (Phase 2, release 1). The meal photo's scaler sent it whole at the size Claude shrinks every
/// image to, and read it with its EXIF ignored, so a page the camera stored sideways (with an orientation tag) went sideways, and small print arrived a few
/// pixels tall. This turns the photo upright by its orientation tag first, then cuts it as <see cref="RecipePagePieces.Plan"/> says, each piece shrunk and
/// re-encoded as a fresh JPEG (the pixels only, so the EXIF block of the camera's file does not come along; the reader strips any that does). The file on
/// disk is not touched. Null when the file cannot be decoded, which the loop reads as an empty photo.
/// </summary>
internal static class RecipePageScaler
{
    private const int Quality = 90;

    public static RecipePage? Read(string path)
    {
        using var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeFile(path, bounds);
        if (bounds.OutWidth <= 0 || bounds.OutHeight <= 0)
        {
            return null;
        }

        var orientation = Orientation(path);
        var turned = orientation is 5 or 6 or 7 or 8;
        var (width, height) = turned ? (bounds.OutHeight, bounds.OutWidth) : (bounds.OutWidth, bounds.OutHeight);
        var pieces = RecipePagePieces.Plan(width, height);
        if (pieces.Count == 0)
        {
            return null;
        }

        // Decode no smaller than the finest piece needs: the largest power of two that still leaves every piece at least its sent size.
        var needed = pieces.Max(piece => Math.Max((double)piece.OutWidth / piece.Width, (double)piece.OutHeight / piece.Height));
        var sample = 1;
        while (1.0 / (sample * 2) >= needed)
        {
            sample *= 2;
        }

        using var options = new BitmapFactory.Options { InSampleSize = sample };
        using var decoded = BitmapFactory.DecodeFile(path, options);
        if (decoded is null)
        {
            return null;
        }

        using var upright = Upright(decoded, orientation);
        var scaleX = (double)upright.Width / width;
        var scaleY = (double)upright.Height / height;
        var sent = new List<byte[]>(pieces.Count);
        foreach (var piece in pieces)
        {
            var x = Math.Clamp((int)Math.Round(piece.X * scaleX), 0, upright.Width - 1);
            var y = Math.Clamp((int)Math.Round(piece.Y * scaleY), 0, upright.Height - 1);
            var w = Math.Clamp((int)Math.Round(piece.Width * scaleX), 1, upright.Width - x);
            var h = Math.Clamp((int)Math.Round(piece.Height * scaleY), 1, upright.Height - y);
            using var cut = Bitmap.CreateBitmap(upright, x, y, w, h)!;
            using var sized = Bitmap.CreateScaledBitmap(cut, Math.Min(piece.OutWidth, w), Math.Min(piece.OutHeight, h), true)!;
            using var stream = new MemoryStream();
            sized.Compress(Bitmap.CompressFormat.Jpeg!, Quality, stream);
            sent.Add(stream.ToArray());
        }

        return new RecipePage(sent);
    }

    // The camera's orientation tag (1 upright; 3 upside down; 6 and 8 a quarter turn; 2, 4, 5 and 7 the mirrored ones). A file with none is upright.
    private static int Orientation(string path)
    {
        try
        {
            return new Android.Media.ExifInterface(path).GetAttributeInt(Android.Media.ExifInterface.TagOrientation, 1);
        }
        catch (Exception e) when (e is IOException or Java.Lang.Exception)
        {
            // Tags that cannot be read are no turn: the page goes as it was taken.
            return 1;
        }
    }

    private static Bitmap Upright(Bitmap decoded, int orientation)
    {
        using var matrix = new Matrix();
        switch (orientation)
        {
            case 2:
                matrix.SetScale(-1, 1);
                break;
            case 3:
                matrix.SetRotate(180);
                break;
            case 4:
                matrix.SetScale(1, -1);
                break;
            case 5:
                matrix.SetRotate(90);
                matrix.PostScale(-1, 1);
                break;
            case 6:
                matrix.SetRotate(90);
                break;
            case 7:
                matrix.SetRotate(-90);
                matrix.PostScale(-1, 1);
                break;
            case 8:
                matrix.SetRotate(-90);
                break;
            default:
                return Bitmap.CreateBitmap(decoded)!;
        }

        return Bitmap.CreateBitmap(decoded, 0, 0, decoded.Width, decoded.Height, matrix, true)!;
    }
}
