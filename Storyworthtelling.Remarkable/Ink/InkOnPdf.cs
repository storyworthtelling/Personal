using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Storyworthtelling.Remarkable.Ink;

/// <summary>A document with its ink drawn on; <paramref name="Unplaced"/> counts the inked pages the document no longer lists.</summary>
public sealed record InkedPdf(byte[] Pdf, int Marks, int Unplaced)
{
    /// <summary>The ink itself, by the printed page it is on.</summary>
    public IReadOnlyList<WrittenPage> Written { get; init; } = [];
}

/// <summary>What was written on one printed page.</summary>
/// <param name="Page">Counted from 0, or null for a sheet added on the tablet.</param>
public sealed record WrittenPage(int? Page, InkPage Ink);

/// <summary>
/// Draws what was written on the tablet onto the PDF it was written on. The cloud keeps the two apart and never puts them
/// together, so a page read back without this is the page as it was sent.
/// </summary>
public static class InkOnPdf
{
    /// <summary>
    /// The tablet's units to an inch of the page, whichever tablet it was: ink is kept in the page's own space, x from its
    /// middle and y from its top, so it does not depend on the glass. Measured by other clients at 226 to 227; our 445 by 594
    /// point pages fill the 1404 by 1872 glass at 227.
    /// </summary>
    public const double UnitsPerInch = 227;

    /// <summary>Points to one of the tablet’s units.</summary>
    public const double PointsPerUnit = 72 / UnitsPerInch;

    // A light pencil tick can be thinner than a reader can see.
    private const double ThinnestLine = 0.6;
    private const double HighlighterStrength = 0.4;

    /// <param name="pdf">The document as it was sent.</param>
    /// <param name="content">Its <c>.content</c> file, which says which page is which.</param>
    /// <param name="inkByPage">Each inked page's <c>.rm</c> file, by page id.</param>
    /// <exception cref="InkUnreadableException">Any of it could not be read, or none of the ink has a page to go on.</exception>
    public static InkedPdf Draw(byte[] pdf, string content, IReadOnlyDictionary<string, byte[]> inkByPage)
    {
        var map = PageMap.Read(content);
        var marks = 0;
        var unplaced = 0;
        var placed = 0;
        var written = new List<WrittenPage>();
        try
        {
            using var source = new MemoryStream(pdf, writable: false);
            using var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
            var printedPages = document.PageCount;
            foreach (var (id, file) in inkByPage.OrderBy(page => page.Key, StringComparer.Ordinal))
            {
                if (map.IsDeleted(id))
                {
                    placed++;
                    continue;
                }

                if (!map.TryFind(id, out var printed) || printed >= printedPages)
                {
                    unplaced++;
                    continue;
                }

                placed++;
                var ink = InkFile.Read(file);
                if (ink.Strokes.Count + ink.Highlights.Count == 0)
                {
                    continue;
                }

                DrawPage(printed is { } number ? document.Pages[number] : AddSheet(document), ink);
                written.Add(new WrittenPage(printed, ink));
                marks += ink.Strokes.Count + ink.Highlights.Count;
            }

            if (unplaced > 0 && placed == 0)
            {
                throw new InkUnreadableException($"none of the {unplaced} inked pages is in the document’s page list");
            }

            using var drawn = new MemoryStream();
            document.Save(drawn, false);
            return new InkedPdf(drawn.ToArray(), marks, unplaced) { Written = written };
        }
        catch (Exception failure) when (failure is not (InkUnreadableException or OutOfMemoryException))
        {
            // Whatever the PDF library throws at a document it can't open or save, the ink did not get onto the page.
            throw new InkUnreadableException("the ink could not be drawn on the PDF", failure);
        }
    }

    // At the end, so the printed pages keep the numbers the readers know them by.
    private static PdfPage AddSheet(PdfDocument document)
    {
        var first = document.Pages[0];
        var (width, height) = (first.Width, first.Height);
        var sheet = document.AddPage();
        sheet.Width = width;
        sheet.Height = height;
        return sheet;
    }

    private static void DrawPage(PdfPage page, InkPage ink)
    {
        using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
        var middle = page.Width.Point / 2;
        foreach (var highlight in ink.Highlights)
        {
            graphics.DrawRectangle(new XSolidBrush(Color(highlight.Color, isHighlighter: true)),
                middle + (highlight.X * PointsPerUnit), highlight.Y * PointsPerUnit, highlight.Width * PointsPerUnit, highlight.Height * PointsPerUnit);
        }

        foreach (var stroke in ink.Strokes)
        {
            var pen = new XPen(Color(stroke.Color, stroke.IsHighlighter), Math.Max(ThinnestLine, stroke.Width * PointsPerUnit))
            {
                LineCap = XLineCap.Round,
                LineJoin = XLineJoin.Round,
            };
            var points = stroke.Points.Select(point => new XPoint(middle + (point.X * PointsPerUnit), point.Y * PointsPerUnit)).ToList();
            if (points.Count == 1)
            {
                points.Add(points[0]); // a dot: a line of no length with round ends
            }

            graphics.DrawLines(pen, points.ToArray());
        }
    }

    private static XColor Color(InkColor color, bool isHighlighter) =>
        XColor.FromArgb(isHighlighter ? (int)(255 * HighlighterStrength) : 255, color.R, color.G, color.B);
}
