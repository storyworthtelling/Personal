using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class PictureFinderTests
{
    private const int Width = 1000;
    private const int Height = 1500;

    private static GreyPhoto Paper(params (int Left, int Top, int Right, int Bottom, byte Light)[] patches)
    {
        var dots = new byte[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                // In shadow toward the spine, as every open book is.
                dots[y * Width + x] = (byte)(230 - Math.Max(0, 150 - x) / 2);
            }
        }
        foreach (var (left, top, right, bottom, light) in patches)
        {
            for (var y = top; y < bottom; y++)
            {
                Array.Fill(dots, light, y * Width + left, right - left);
            }
        }
        return new GreyPhoto(dots, Width, Height);
    }

    private static ReadLine Line(string text, double left, double top, double size = 20) =>
        new([new ReadWord(text, new Box(left, top, left + text.Length * 12, top + size))], size, top + size);

    [Fact]
    public void APictureIsFoundWhereItStands()
    {
        var box = Assert.Single(PictureFinder.Find(new ReadPage(Width, Height, []), Paper((200, 300, 800, 700, 120))));

        Assert.InRange(box.Left, 190, 210);
        Assert.InRange(box.Top, 290, 310);
        Assert.InRange(box.Right, 790, 810);
        Assert.InRange(box.Bottom, 690, 710);
    }

    [Fact]
    public void ThePageItselfHasNone() => Assert.Empty(PictureFinder.Find(new ReadPage(Width, Height, []), Paper()));

    [Fact]
    public void HandwritingInAMarginIsNotAPicture() =>
        Assert.Empty(PictureFinder.Find(new ReadPage(Width, Height, []), Paper((840, 300, 960, 700, 90))));

    [Fact]
    public void WordsOnATintedPanelStayWords()
    {
        var lines = Enumerable.Range(0, 12).Select(i => Line(new string('n', 48), 210, 310 + i * 32)).ToList();

        Assert.Empty(PictureFinder.Find(new ReadPage(Width, Height, lines), Paper((200, 300, 800, 700, 150))));
    }

    [Fact]
    public void AMapKeepsItsLetteringToItself()
    {
        var page = new ReadPage(Width, Height, [Line("The harbor froze that week.", 200, 200), Line("Saltmarsh", 400, 500)]);

        var found = PictureFinder.With(page, Paper((200, 300, 800, 900, 150)));

        Assert.Single(found.Pictures);
        Assert.Equal("The harbor froze that week.", Assert.Single(found.Lines).Text);
    }
}
