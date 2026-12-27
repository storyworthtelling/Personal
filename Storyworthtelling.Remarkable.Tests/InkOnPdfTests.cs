using Storyworthtelling.Remarkable.Ink;
using Storyworthtelling.Remarkable.Tests.Support;

namespace Storyworthtelling.Remarkable.Tests;

public class InkOnPdfTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void AStrokeIsReadInEitherPointFormat(byte version)
    {
        var page = InkFile.Read(InkFixtures.File(InkFixtures.Line(15, 6, [(-10, 20), (30, 40)], version)));

        var stroke = Assert.Single(page.Strokes);
        Assert.Equal([(-10f, 20f), (30f, 40f)], stroke.Points.Select(point => (point.X, point.Y)));
        Assert.Equal(4, stroke.Width);
        Assert.False(stroke.IsHighlighter);
        Assert.Equal((78, 105, 201), (stroke.Color.R, stroke.Color.G, stroke.Color.B));
    }

    [Fact]
    public void AHighlightersOwnColorIsKeptAndAnUnknownOneIsStillInk()
    {
        var page = InkFile.Read(InkFixtures.File(
            InkFixtures.Line(18, 9, [(0, 0), (9, 0)], rgba: 0xFF102030), InkFixtures.Line(17, 77, [(0, 0), (9, 0)])));

        Assert.True(page.Strokes[0].IsHighlighter);
        Assert.Equal((0x10, 0x20, 0x30), (page.Strokes[0].Color.R, page.Strokes[0].Color.G, page.Strokes[0].Color.B));
        Assert.Equal((0, 0, 0), (page.Strokes[1].Color.R, page.Strokes[1].Color.G, page.Strokes[1].Color.B));
    }

    [Fact]
    public void ErasedStrokesAndTheErasersOwnAreNotInk()
    {
        var page = InkFile.Read(InkFixtures.File(
            InkFixtures.Erased(), InkFixtures.Line(6, 0, [(0, 0), (9, 0)]), InkFixtures.Line(8, 0, [(0, 0), (9, 0)])));

        Assert.Empty(page.Strokes);
    }

    [Fact]
    public void AFileItDoesNotKnowOrThatIsCutShortIsRefused()
    {
        var whole = InkFixtures.File(InkFixtures.Line((0, 0), (9, 0)));

        Assert.Throws<InkUnreadableException>(() => InkFile.Read([1, 2, 3]));
        Assert.Throws<InkUnreadableException>(() => InkFile.Read(System.Text.Encoding.ASCII.GetBytes(InkFixtures.Header.Replace('6', '7'))));
        Assert.Throws<InkUnreadableException>(() => InkFile.Read(whole[..^5]));
        Assert.Throws<InkUnreadableException>(() => InkFile.Read(InkFixtures.File(InkFixtures.Block(5, 2, [9, 9, 9]))));
    }

    // 227 of the tablet's units to the inch, x from the middle of the page and y from its top: the corners of the
    // tablet's glass (1404 by 1872) land on the corners of the page our documents are drawn at (445 by 594).
    [Theory]
    [InlineData(-702, 0, 0, 594)]
    [InlineData(702, 1872, 445, 0)]
    [InlineData(0, 936, 222.5, 297)]
    public void InkLandsWhereItWasWritten(float x, float y, double pdfX, double pdfY)
    {
        var result = Draw(InkFixtures.Pdf(1), InkFixtures.Content(("a", 0)), ("a", InkFixtures.File(InkFixtures.Line((x, y), (x + 1, y)))));

        using var document = UglyToad.PdfPig.PdfDocument.Open(result.Pdf);
        var start = document.GetPage(1).Paths.Single().Single().Commands
            .OfType<UglyToad.PdfPig.Core.PdfSubpath.Move>().Single().Location;
        Assert.Equal(pdfX, start.X, 0.5);
        Assert.Equal(pdfY, start.Y, 0.5);
    }

    [Fact]
    public void AMarkerOverPrintedWordsIsDrawnToo()
    {
        var result = Draw(InkFixtures.Pdf(1), InkFixtures.Content(("a", 0)), ("a", InkFixtures.File(InkFixtures.Highlight(-50, 100, 100, 30))));

        Assert.Equal(1, result.Marks);
        Assert.Equal([1], InkFixtures.PathsPerPage(result.Pdf));
    }

    [Fact]
    public void AnAddedSheetGoesAtTheEndSoThePrintedPagesKeepTheirNumbers()
    {
        var ink = InkFixtures.File(InkFixtures.Line((0, 10), (9, 10)));

        var result = Draw(InkFixtures.Pdf(2), InkFixtures.Content(("a", 0), ("added", null), ("b", 1)), ("added", ink), ("b", ink));

        Assert.Equal([0, 1, 1], InkFixtures.PathsPerPage(result.Pdf));
        // The strokes themselves are handed back too, by the page they are on.
        Assert.Equal([null, 1], result.Written.Select(page => page.Page));
        Assert.All(result.Written, page => Assert.Single(page.Ink.Strokes));
    }

    [Theory]
    [InlineData("{\"pages\":[\"a\",\"b\"],\"redirectionPageMap\":[1,0]}", 1, 0)]
    [InlineData("{\"pages\":[\"a\",\"b\"]}", 0, 1)]
    public void AnOlderPageListIsRead(string content, int first, int second)
    {
        var result = Draw(InkFixtures.Pdf(2), content, ("b", InkFixtures.File(InkFixtures.Line((0, 10), (9, 10)))));

        Assert.Equal([first, second], InkFixtures.PathsPerPage(result.Pdf));
    }

    [Fact]
    public void InkOnADeletedPageIsLeftOutAndInkWithNoPageIsRefusedWhenThereIsNoOther()
    {
        var ink = InkFixtures.File(InkFixtures.Line((0, 10), (9, 10)));
        const string Deleted = "{\"cPages\":{\"pages\":[{\"id\":\"a\",\"redir\":{\"value\":0}},{\"id\":\"gone\",\"deleted\":{\"value\":1}}]}}";

        Assert.Equal(0, Draw(InkFixtures.Pdf(1), Deleted, ("gone", ink)).Marks);
        Assert.Equal(1, Draw(InkFixtures.Pdf(1), Deleted, ("a", ink), ("stray", ink)).Unplaced);
        Assert.Throws<InkUnreadableException>(() => Draw(InkFixtures.Pdf(1), Deleted, ("stray", ink)));
        Assert.Throws<InkUnreadableException>(() => Draw(InkFixtures.Pdf(1), InkFixtures.Content(("a", 4)), ("a", ink)));
        Assert.Throws<InkUnreadableException>(() => Draw(InkFixtures.Pdf(1), "{}", ("a", ink)));
        Assert.Throws<InkUnreadableException>(() => Draw([1, 2, 3], InkFixtures.Content(("a", 0)), ("a", ink)));
    }

    private static InkedPdf Draw(byte[] pdf, string content, params (string Page, byte[] Ink)[] ink) =>
        InkOnPdf.Draw(pdf, content, ink.ToDictionary(page => page.Page, page => page.Ink));
}
