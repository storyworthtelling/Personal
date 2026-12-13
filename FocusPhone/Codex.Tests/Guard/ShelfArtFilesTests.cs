using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The painted clock and bookends ship as files in Flyleaf, and the layout knows each one's size. If a
/// painting is replaced at another size and the numbers are not, the clock's hands miss its dial and a
/// bookend is stretched again, with nothing failing. So the numbers are read back from the files.
/// </summary>
public class ShelfArtFilesTests
{
    private static string Art(string name) =>
        Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "Resources", "drawable-nodpi", name + ".webp");

    [Fact]
    public void TheClockPaintingIsTheSizeTheLayoutExpects()
    {
        var (width, height) = WebpSize(Art(MantelClockArt.Drawable));

        Assert.Equal(MantelClockArt.PixelWidth, width);
        Assert.Equal(MantelClockArt.PixelHeight, height);
    }

    [Fact]
    public void EveryBookendPaintingIsTheSizeTheLayoutExpects()
    {
        foreach (var category in CategoryCatalog.Seed().Categories)
        {
            var painted = PaintedBookends.For(category.Glyph)!.Value;
            var (width, height) = WebpSize(Art(painted.Drawable));

            Assert.True(painted.PixelWidth == width && painted.PixelHeight == height,
                $"{painted.Drawable} is {width}×{height}, the layout says {painted.PixelWidth}×{painted.PixelHeight}");
        }
    }

    /// <summary>A WebP with an alpha channel opens with a VP8X chunk carrying the canvas size, less one, in 24 bits.</summary>
    private static (int Width, int Height) WebpSize(string path)
    {
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Equal("WEBPVP8X", System.Text.Encoding.ASCII.GetString(bytes, 8, 8));
        var width = 1 + (bytes[24] | (bytes[25] << 8) | (bytes[26] << 16));
        var height = 1 + (bytes[27] | (bytes[28] << 8) | (bytes[29] << 16));
        return (width, height);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".github")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName
            ?? throw new DirectoryNotFoundException("Could not locate the repo root (.github) above " + AppContext.BaseDirectory);
    }
}
