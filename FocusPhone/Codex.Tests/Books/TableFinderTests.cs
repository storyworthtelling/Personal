using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class TableFinderTests
{
    private static ReadLine Words(double foot, params (double Left, string Text)[] cells) => new(cells.SelectMany(cell =>
    {
        var left = cell.Left;
        return cell.Text.Split(' ').Select(word =>
        {
            var read = new ReadWord(word, new Box(left, foot - 20, left + word.Length * 11, foot));
            left += word.Length * 11 + 9;
            return read;
        }).ToList();
    }).ToList(), 20, foot);

    private static ReadPage Page(params ReadLine[] lines) => new(1000, 1500, lines, []);

    private static IEnumerable<ReadLine> Table(double foot) => Enumerable.Range(0, 7).Select(row => row == 3
        ? Words(foot + row * 36, (100, "firkin"), (300, "about nine gallons"))
        : Words(foot + row * 36, (100, "peck"), (300, "about two gallons"), (760, "8 quarts")));

    private static IEnumerable<ReadLine> Prose(double foot, int count) =>
        Enumerable.Range(0, count).Select(row => Words(foot + row * 36, (100, "the ice came in the second week of the new year and stayed until spring")));

    [Fact]
    public void ATableIsKeptAsAPictureWithItsWordsLeftToIt()
    {
        var page = TableFinder.With(Page([.. Prose(200, 4), .. Table(400), .. Prose(700, 4)]));

        var table = Assert.Single(page.Pictures);
        Assert.InRange(table.Top, 360, 380);
        Assert.InRange(table.Bottom, 616, 640);
        Assert.Equal(8, page.Lines.Count);
    }

    [Fact]
    public void CellsReadAsLinesOfTheirOwnAreStillATable()
    {
        var cells = Table(400).SelectMany(row => row.Words.GroupBy(word => word.Box.Left < 290 ? 0 : word.Box.Left < 700 ? 1 : 2)
            .Select(cell => new ReadLine(cell.ToList(), 20, row.Foot))).ToArray();

        Assert.Single(TableFinder.Find(Page(cells)));
    }

    [Fact]
    public void ProseHasNone() => Assert.Empty(TableFinder.Find(Page([.. Prose(200, 30)])));

    [Fact]
    public void ThreeColumnsOfProseAreNotATable() =>
        Assert.Empty(TableFinder.Find(Page([.. Enumerable.Range(0, 20).Select(row => Words(200 + row * 36,
            (60, "ice came in the second"), (350, "week of the new year and"), (680, "stayed until the spring")))])));

    [Fact]
    public void ABiblesThreeColumnsAreNotATable()
    {
        var page = Page([Words(90, (400, "2 Corinthians 1:12")), .. Table(400)]);

        Assert.Empty(TableFinder.With(page).Pictures);
    }
}
