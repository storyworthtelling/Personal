using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>Drawn photos: a dark table, light paper, and grey strokes for print. No real page is kept here.</summary>
public class SpreadFinderTests
{
    private const int Wide = 900;
    private const int Tall = 700;

    [Fact]
    public void TheSpineIsTheFoldInTheWhiteBandAndNotTheDarkestColumn()
    {
        // A column of tiny print stands hard by the spine on both pages, as in a study Bible.
        var spread = SpreadFinder.Find(Book(spine: 430, lean: 0), two: true)!;

        Assert.False(spread.Sideways);
        Assert.Equal(2, spread.Pages.Count);
        Assert.All(spread.Pages, page => Assert.InRange(page.Fold!.Value.At, 426, 434));
        Assert.False(spread.Pages[0].Fold!.Value.PageIsPast);
        Assert.True(spread.Pages[1].Fold!.Value.PageIsPast);
    }

    [Fact]
    public void ALeaningBookKeepsItsWordsOnTheirOwnPages()
    {
        var spread = SpreadFinder.Find(Book(spine: 450, lean: 0.05), two: true)!;

        foreach (var y in new[] { 120, 350, 580 })
        {
            Assert.InRange(spread.Pages[0].Fold!.Value.Place(y), 450 + 0.05 * (y - Tall / 2.0) - 5, 450 + 0.05 * (y - Tall / 2.0) + 5);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACurvedPageIsLaidFlatWhicheverWayThePhoneWasHeld(bool sideways)
    {
        // The paper dips by 40 dots toward the spine, and a line of ink dips with it.
        static double Dip(int x) => 40 * Math.Pow(1 - Math.Min(1, Math.Abs(x - 450) / 200.0), 2);
        var photo = Table((x, y) => x is > 50 and < 850 && y - Dip(x) is > 100 and < 600, (x, y) => Math.Abs(x - 450) < 2 || y - Dip(x) is >= 200 and < 206 && Math.Abs(x - 450) is > 30 and < 380);
        photo = sideways ? Turned(photo) : photo;

        foreach (var page in SpreadFinder.Find(photo, two: true)!.Pages)
        {
            var flat = page.Flat(photo, over: sideways);
            var line = Enumerable.Range(0, 10).Select(i => flat.Width * (i + 2) / 14)
                .Select(x => Enumerable.Range(0, flat.Height / 2).MinBy(y => (int)flat[sideways ? flat.Width - 1 - x : x, y] + flat[sideways ? flat.Width - 1 - x : x, y + 1])).ToList();
            Assert.True(line.Max() - line.Min() <= 14, string.Join(" ", line));
        }
    }

    [Fact]
    public void TurnedOverIsTheSamePageUpsideDown()
    {
        var photo = Book(spine: 430, lean: 0);
        var page = SpreadFinder.Find(photo, two: true)!.Pages[0];
        var (up, down) = (page.Flat(photo, over: false), page.Flat(photo, over: true));

        Assert.Equal((up.Width, up.Height), (down.Width, down.Height));
        Assert.InRange(up[100, 150] - down[up.Width - 101, up.Height - 151], -3, 3);
    }

    [Fact]
    public void AShadowAndPrintShowingThroughFadeAndInkStays()
    {
        var dots = new byte[200 * 100];
        for (var i = 0; i < dots.Length; i++)
        {
            var (x, y) = (i % 200, i / 200);
            var paper = 230 - x * 0.7;
            dots[i] = (byte)(y % 20 < 4 && x % 9 < 4 ? paper * 0.3 : y % 20 is > 10 and < 14 && x % 9 < 4 ? paper * 0.9 : paper);
        }
        var even = new GreyPhoto(dots, 200, 100).Even(18);

        Assert.True(even[1, 41] < 40 && even[190, 41] < 40);
        Assert.True(even[100, 57] > 245 && even[190, 57] > 245);
        Assert.True(even[100, 52] > 245);
    }

    [Fact]
    public void APhoneTurnedToFillTheFrameSeesTheBookSideways()
    {
        var spread = SpreadFinder.Find(Turned(Book(spine: 430, lean: 0)), two: true)!;

        Assert.True(spread.Sideways);
        Assert.InRange(spread.Pages[0].Fold!.Value.At, 426, 434);
    }

    [Fact]
    public void OnePageIsTakenWholeAndUpright()
    {
        var one = SpreadFinder.Find(Turned(Table((x, y) => x is > 120 and < 780 && y is > 100 and < 600, (_, _) => false)), two: false)!;

        Assert.False(one.Sideways);
        var page = Assert.Single(one.Pages);
        Assert.Null(page.Fold);
        // Drawn 659 by 499; the edge is smoothed, which may trim a few dots but never print.
        Assert.InRange(page.Width, 485, 510);
        Assert.InRange(page.Height, 645, 670);
        Assert.InRange(page.Outline.Min(spot => spot.Y), 112, 130);
    }

    [Fact]
    public void ABareTableHasNoPages() => Assert.Null(SpreadFinder.Find(Table((_, _) => false, (_, _) => false), two: true));

    [Fact]
    public void ABigPhotoIsMeasuredInItsOwnDots()
    {
        var small = Book(spine: 430, lean: 0);
        var big = new byte[Wide * 3 * Tall * 3];
        for (var i = 0; i < big.Length; i++)
        {
            big[i] = small[i % (Wide * 3) / 3, i / (Wide * 3) / 3];
        }

        Assert.InRange(SpreadFinder.Find(new GreyPhoto(big, Wide * 3, Tall * 3), two: true)!.Pages[0].Fold!.Value.At, 1250, 1330);
    }

    private static GreyPhoto Book(int spine, double lean)
    {
        double From(int x, int y) => x - spine - lean * (y - Tall / 2.0);
        return Table((x, y) => x is > 50 and < 850 && y is > 60 and < 640, (x, y) =>
        {
            var away = Math.Abs(From(x, y));
            // Lines of print: a narrow dark column from 22 to 70 dots off the spine, then two columns with a gap.
            var column = away is > 22 and < 70 or > 80 and < 200 or > 212 and < 330;
            var dark = away < 70 ? y % 5 < 3 : y % 10 < 5;
            return y is > 90 and < 610 && (away < 2 || (column && dark && (x + y / 5 * 3) % 7 < 5));
        });
    }

    private static GreyPhoto Table(Func<int, int, bool> paper, Func<int, int, bool> ink)
    {
        var dots = new byte[Wide * Tall];
        for (var i = 0; i < dots.Length; i++)
        {
            var (x, y) = (i % Wide, i / Wide);
            dots[i] = (byte)((ink(x, y) ? 90 : paper(x, y) ? 215 : 40) + (x * 31 + y * 17) % 9);
        }
        return new GreyPhoto(dots, Wide, Tall);
    }

    private static GreyPhoto Turned(GreyPhoto photo)
    {
        var dots = new byte[photo.Dots.Length];
        for (var y = 0; y < photo.Height; y++)
        {
            for (var x = 0; x < photo.Width; x++)
            {
                dots[x * photo.Height + y] = photo[x, y];
            }
        }
        return new GreyPhoto(dots, photo.Height, photo.Width);
    }
}
