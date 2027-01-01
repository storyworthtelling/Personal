using Codex.BookPaper;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using SkiaSharp;

namespace Foreword.Infrastructure.Reading;

/// <summary>Draws a verse's translation for reading: its own ink on white, and nothing of the page around it.</summary>
public static class TranslationPictures
{
    /// <summary>The most a picture is read at without being shrunk.</summary>
    internal const int LongestSide = 1568;

    private const float Scale = 3;
    private const float Around = 8;

    public static byte[] Of(VerseTranslation verse)
    {
        var ink = InterlinearPages.InkOf(verse.Strokes);
        var points = ink.SelectMany(line => line.Points).DefaultIfEmpty().ToList();
        var (left, top) = (points.Min(point => point.X) - Around, points.Min(point => point.Y) - Around);
        var (wide, tall) = (points.Max(point => point.X) + Around - left, points.Max(point => point.Y) + Around - top);
        var scale = Math.Min(Scale, LongestSide / Math.Max(wide, tall));

        using var surface = SKSurface.Create(new SKImageInfo((int)(wide * scale), (int)(tall * scale)));
        surface.Canvas.Clear(SKColors.White);
        surface.Canvas.Scale(scale);
        // Black, since a pale pen is harder to read.
        ink.ForEach(line => BookDocument.Draw(surface.Canvas, line.IsHighlighter ? line : line with { Color = SKColors.Black }, -left, -top, 1));
        using var png = surface.Snapshot().Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
