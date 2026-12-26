using Folio.Domain.Outlines;
using Folio.Infrastructure.Imaging;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Actions;

namespace Folio.Tests.Outlines;

/// <summary>The printed reading (board 10), read back as a PDF.</summary>
public class OutlineDocumentTests
{
    private static byte[] Render() => OutlineDocument.Render(new OutlinePages("The Ember Charter", "Outline for book 3", 2,
        [.. OutlineParts.All.Select(part => new OutlineRead(part, part == OutlinePart.Pace ? OutlineStanding.Work : OutlineStanding.Good,
            $"The {part} line.", $"The {part} assessment.\n\nIts second paragraph.")
        {
            Points = [new OutlinePoint("Where it turns", "The trial comes first.")],
            LookAt = [new OutlineLook("Give the journey a pursuer", "Ch. 12 to 16")],
            Fixed = part == OutlinePart.Arcs ? ["Give Ilse a choice (Ch. 4)"] : [],
            Sags = part != OutlinePart.Pace ? [] : [new OutlineSag(12, 16, "travel, no stakes")],
            Beats = part != OutlinePart.Pace ? [] : [.. Enumerable.Range(1, 16).Select(n => new OutlineBeat($"Chapter {n}", n < 12 ? n / 12d : 0.2, n == 11 ? "the trial" : ""))],
        })],
        [new OutlineRead(OutlinePart.Pace, OutlineStanding.Broken, "", "")]));

    private static string Text(IEnumerable<UglyToad.PdfPig.Content.Page> pages) =>
        string.Concat(pages.Select(page => page.Text)).Replace(" ", string.Empty, StringComparison.Ordinal);

    [Fact]
    public void ItPrintsEveryPartWithItsVerdictWhatMovedAndWhatToLookAt()
    {
        var pdf = Render();
        if (Environment.GetEnvironmentVariable("OUTLINE_PDF") is { Length: > 0 } path)
            File.WriteAllBytes(path, pdf);
        using var document = PdfDocument.Open(new MemoryStream(pdf));
        var text = Text(document.GetPages());
        foreach (var part in OutlineParts.All)
            Assert.Contains($"The{part}assessment.", text, StringComparison.Ordinal);
        Assert.Contains("Outlineforbook3·outline2", text, StringComparison.Ordinal);
        Assert.Contains("UpfromStalls", text, StringComparison.Ordinal);
        Assert.Contains("Plannedtension,chapterbychapter", text, StringComparison.Ordinal);
        Assert.Contains("12–16:travel,nostakes", text, StringComparison.Ordinal);
        Assert.Contains("thetrial", text, StringComparison.Ordinal);
        Assert.Contains("Whattolookat", text, StringComparison.Ordinal);
        Assert.Contains("Putrightsincethelastoutline", text, StringComparison.Ordinal);
        Assert.Equal("The Ember Charter · outline: outline reading", document.Information.Title);
    }

    [Fact]
    public void EveryPartHasATabThatOpensIt()
    {
        using var document = PdfDocument.Open(new MemoryStream(Render()));
        Assert.True(document.GetPage(1).GetAnnotations().Select(a => a.Action).OfType<AbstractGoToAction>().Count() >= 5);
    }
}
