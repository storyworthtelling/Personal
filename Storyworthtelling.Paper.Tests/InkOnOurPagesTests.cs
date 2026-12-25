using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable.Ink;
using Storyworthtelling.Remarkable.Tests.Support;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;

namespace Storyworthtelling.Paper.Tests;

// The pages the tablet sends back are ones this library drew, through canvases that were scaled and moved. Ink drawn on
// them has to start from a clean page: a transform left behind would put every tick beside its box.
public class InkOnOurPagesTests
{
    [Theory]
    [InlineData(-702, 0, 0, RemarkablePage.Height)]
    [InlineData(0, 936, RemarkablePage.Width / 2, RemarkablePage.Height / 2)]
    [InlineData(690, 1872, 441.35, 0)]
    public void InkLandsWhereItWasWrittenOnAPageWeDrew(float x, float y, double pdfX, double pdfY)
    {
        using var sink = new VectorPdfSink();
        var canvas = sink.BeginPage(RemarkablePage.Width, RemarkablePage.Height);
        canvas.Translate(30, 40);
        canvas.Scale(0.5f);
        sink.EndPage();

        var inked = InkOnPdf.Draw(sink.Close(), InkFixtures.Content(("a", 0)),
            new Dictionary<string, byte[]> { ["a"] = InkFixtures.File(InkFixtures.Line((x, y), (x + 10, y))) });

        using var document = PdfDocument.Open(inked.Pdf);
        var starts = document.GetPage(1).Paths.SelectMany(path => path).SelectMany(path => path.Commands)
            .OfType<PdfSubpath.Move>().Select(move => move.Location).ToList();
        Assert.Contains(starts, start => Math.Abs(start.X - pdfX) < 0.5 && Math.Abs(start.Y - pdfY) < 0.5);
    }
}
