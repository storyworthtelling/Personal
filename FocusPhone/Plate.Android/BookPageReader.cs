using Android.Graphics;
using Codex.Domain.Books;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace Plate;

/// <summary>One page laid flat and read.</summary>
/// <param name="Flattened">Whether it was bent, leaning or had its neighbor beside it.</param>
internal sealed record PageRead(Bitmap Picture, ReadPage Page, IReadOnlyList<int> Numbers, double Crisp, bool Flattened) : IDisposable
{
    public void Dispose() => Picture.Dispose();
}

/// <summary>
/// Reads a scanned page: lays it flat by its own print, evens the light and reads it with the phone's own text reader.
/// Nothing leaves the phone. Slow, and always off the UI thread.
/// </summary>
internal static class BookPageReader
{
    // More than a letter's height at any size worth reading, so the light is evened over paper and not over a letter.
    private const int EvenReach = 40;
    private const double HalfAQuarter = 45;
    private const int EnoughLines = 5;

    /// <param name="scan">The page as scanned. It is let go of here.</param>
    public static PageRead Read(Bitmap scan)
    {
        using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions!);
        var read = Read(recognizer, scan, out var tilt);
        // A page lying on its side or its head, as a map often does, is stood up and read once more.
        var quarters = (int)Math.Round(tilt / 90) * 90;
        if (Math.Abs(tilt) <= HalfAQuarter || quarters == 0)
        {
            scan.Dispose();
            return read;
        }
        read.Dispose();
        using var matrix = new Matrix();
        matrix.PostRotate(-quarters);
        var upright = Bitmap.CreateBitmap(scan, 0, 0, scan.Width, scan.Height, matrix, true)!;
        scan.Dispose();
        using (upright)
        {
            return Read(recognizer, upright, out _);
        }
    }

    private static PageRead Read(ITextRecognizer recognizer, Bitmap scan, out double tilt)
    {
        var (width, height) = (scan.Width, scan.Height);
        var pixels = new int[width * height];
        scan.GetPixels(pixels, 0, width, 0, 0, width, height);
        var grey = Grey(pixels, width, height);
        var shape = FlatPage.Of(grey);
        var even = (shape.Changes ? shape.Flat(grey) : grey).Even(EvenReach);
        var page = Words(recognizer, even, out tilt);
        page = RuleFinder.With(TableFinder.With(PictureFinder.With(page, even)), even);
        var picture = shape.Changes ? Picture(shape, pixels, width, height) : Bitmap.CreateBitmap(pixels, width, height, Bitmap.Config.Argb8888!)!;
        return new PageRead(picture, page, PageLabeller.NumbersSeen(page), Print.Crisp(even, page), shape.Changes);
    }

    // The words on a flat page, and which way they lean.
    private static ReadPage Words(ITextRecognizer recognizer, GreyPhoto even, out double tilt)
    {
        using var picture = Shown(even);
        var text = Android.Gms.Tasks.TasksClass.Await(
            recognizer.Process(InputImage.FromBitmap(picture, 0)), 60, Java.Util.Concurrent.TimeUnit.Seconds!) as Text;
        var lines = new List<ReadLine>();
        var tilts = new List<double>();
        foreach (var line in (text?.TextBlocks ?? []).SelectMany(block => block.Lines))
        {
            tilts.Add(line.Angle);
            var words = line.Elements.Select(word => (IReadOnlyList<ReadSymbol>)[.. word.Symbols
                .Where(symbol => symbol.BoundingBox is not null && !string.IsNullOrEmpty(symbol.Text))
                .Select(symbol => new ReadSymbol(symbol.Text!, BoxOf(symbol.BoundingBox!), symbol.Confidence))]);
            if (LineReader.From(words, even) is { } read)
            {
                lines.Add(read);
            }
        }
        // Upside down, half of them may read as 180 and half as -180.
        tilt = tilts.Count < EnoughLines ? 0 : tilts.Count(Turned) * 2 < tilts.Count ? 0 : LineReader.Median(tilts.Where(Turned).Select(one => one < -135 ? one + 360 : one));
        return new ReadPage(even.Width, even.Height, lines, []);
    }

    private static bool Turned(double tilt) => Math.Abs(tilt) > HalfAQuarter;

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
    private static Bitmap Picture(FlatPage shape, int[] pixels, int width, int height)
    {
        var (across, down) = (shape.Width, shape.Height);
        var colors = new int[across * down];
        Parallel.For(0, down, y =>
        {
            for (var x = 0; x < across; x++)
            {
                var from = shape.Source(x, y) ?? new Spot(-1, -1);
                var (left, top) = ((int)Math.Round(from.X), (int)Math.Round(from.Y));
                colors[y * across + x] = left >= 0 && top >= 0 && left < width && top < height ? pixels[top * width + left] : unchecked((int)0xFFFFFFFF);
            }
        });
        return Bitmap.CreateBitmap(colors, across, down, Bitmap.Config.Argb8888!)!;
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
}
