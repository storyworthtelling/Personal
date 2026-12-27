using Android.Content;
using Android.Graphics;
using Android.Media;
using Codex.Domain.Books;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace Plate;

/// <summary>One page cut from a photo, laid flat and read.</summary>
internal sealed record PageRead(Bitmap Picture, ReadPage Page, IReadOnlyList<int> Numbers, double Crisp) : IDisposable
{
    public void Dispose() => Picture.Dispose();
}

/// <summary>
/// Turns a photo of an open book into its pages: finds them, lays each flat, evens the light and reads it with the phone's
/// own text reader. Nothing leaves the phone. Slow, and always off the UI thread.
/// </summary>
internal static class BookPageReader
{
    // More than a letter's height at any size worth reading, so the light is evened over paper and not over a letter.
    private const int EvenReach = 40;
    private const double UpsideDown = 90;

    /// <returns>The pages left to right, or null when there is no paper in the photo.</returns>
    public static IReadOnlyList<PageRead>? Read(Context context, string file, bool two)
    {
        var (pixels, width, height) = Pixels(file);
        var photo = Grey(pixels, width, height);
        if (SpreadFinder.Find(photo, two) is not { } spread)
        {
            return null;
        }

        using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions!);
        var over = BookStore.Over;
        var turned = false;
        var read = new List<PageRead>();
        // Upside down, the page that comes first in the photo is the right-hand one.
        for (var i = 0; i < spread.Pages.Count; i++)
        {
            var shape = spread.Pages[over ? spread.Pages.Count - 1 - i : i];
            var (page, tilt, even) = Words(recognizer, shape.Flat(photo, over));
            if (tilt > UpsideDown && !turned)
            {
                // Every page of the book lies the same way, so it starts again the other way up, once, and remembers.
                (over, turned) = (!over, true);
                BookStore.Over = over;
                read.ForEach(done => done.Dispose());
                read.Clear();
                i = -1;
                continue;
            }
            read.Add(new PageRead(Picture(shape, pixels, width, height, over), page, PageLabeller.NumbersSeen(page), Print.Crisp(even, page)));
        }
        return read;
    }

    // The words on a flat page, and how far they are turned.
    private static (ReadPage Page, double Tilt, GreyPhoto Even) Words(ITextRecognizer recognizer, GreyPhoto flat)
    {
        var even = flat.Even(EvenReach);
        using var picture = Shown(even);
        var text = Android.Gms.Tasks.TasksClass.Await(
            recognizer.Process(InputImage.FromBitmap(picture, 0)), 60, Java.Util.Concurrent.TimeUnit.Seconds!) as Text;
        var lines = new List<ReadLine>();
        var tilts = new List<double>();
        foreach (var line in (text?.TextBlocks ?? []).SelectMany(block => block.Lines))
        {
            tilts.Add(Math.Abs(line.Angle));
            var words = line.Elements.Select(word => (IReadOnlyList<ReadSymbol>)[.. word.Symbols
                .Where(symbol => symbol.BoundingBox is not null && !string.IsNullOrEmpty(symbol.Text))
                .Select(symbol => new ReadSymbol(symbol.Text!, BoxOf(symbol.BoundingBox!), symbol.Confidence))]);
            if (LineReader.From(words, even) is { } read)
            {
                lines.Add(read);
            }
        }
        tilts.Sort();
        return (RuleFinder.With(PictureFinder.With(new ReadPage(flat.Width, flat.Height, lines), flat), even), tilts.Count == 0 ? 0 : tilts[tilts.Count / 2], even);
    }

    private static Box BoxOf(Rect box) => new(box.Left, box.Top, box.Right, box.Bottom);

    private static Bitmap Shown(GreyPhoto photo)
    {
        var colors = new int[photo.Dots.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = unchecked((int)0xFF000000) | (photo.Dots[i] * 0x010101);
        }
        return Bitmap.CreateBitmap(colors, photo.Width, photo.Height, Bitmap.Config.Argb8888!)!;
    }

    // The flat page in its own colors, for the grid and for any map or picture on it.
    private static Bitmap Picture(PageShape shape, int[] pixels, int width, int height, bool over)
    {
        var (across, down) = (shape.Width, shape.Height);
        var colors = new int[across * down];
        Parallel.For(0, down, y =>
        {
            for (var x = 0; x < across; x++)
            {
                var from = shape.Source(x, y, over);
                colors[y * across + x] = pixels[(int)Math.Clamp(from.Y, 0, height - 1) * width + (int)Math.Clamp(from.X, 0, width - 1)];
            }
        });
        return Bitmap.CreateBitmap(colors, across, down, Bitmap.Config.Argb8888!)!;
    }

    private static (int[] Pixels, int Width, int Height) Pixels(string file)
    {
        using var picture = BitmapFactory.DecodeFile(file) ?? throw new IOException("A photo of a page can’t be opened.");
        var pixels = new int[picture.Width * picture.Height];
        picture.GetPixels(pixels, 0, picture.Width, 0, 0, picture.Width, picture.Height);
        return (pixels, picture.Width, picture.Height);
    }

    private static GreyPhoto Grey(int[] pixels, int width, int height)
    {
        var dots = new byte[pixels.Length];
        Parallel.For(0, height, y =>
        {
            for (var i = y * width; i < (y + 1) * width; i++)
            {
                var color = pixels[i];
                dots[i] = (byte)((((color >> 16) & 0xFF) * 77 + ((color >> 8) & 0xFF) * 150 + (color & 0xFF) * 29) >> 8);
            }
        });
        return new GreyPhoto(dots, width, height);
    }

    /// <summary>A cover: its own paper cut out where that can be seen, or else the whole photo, upright and no bigger than Claude needs.</summary>
    public static Bitmap Cover(string file)
    {
        const int LongSide = 1400;
        using var whole = BitmapFactory.DecodeFile(file) ?? throw new IOException("A photo of a cover can’t be opened.");
        using var exif = new ExifInterface(file);
        var turn = exif.GetAttributeInt(ExifInterface.TagOrientation, 1) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        var scale = Math.Min(1f, LongSide / (float)Math.Max(whole.Width, whole.Height));
        using var matrix = new Matrix();
        matrix.PostScale(scale, scale);
        matrix.PostRotate(turn);
        var upright = Bitmap.CreateBitmap(whole, 0, 0, whole.Width, whole.Height, matrix, true)!;

        var pixels = new int[upright.Width * upright.Height];
        upright.GetPixels(pixels, 0, upright.Width, 0, 0, upright.Width, upright.Height);
        if (SpreadFinder.Find(Grey(pixels, upright.Width, upright.Height), two: false) is not { Sideways: false, Pages: [var cover] })
        {
            return upright;
        }
        using (upright)
        {
            return Picture(cover, pixels, upright.Width, upright.Height, over: false);
        }
    }
}
