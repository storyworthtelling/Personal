using Codex.ChartPaper;
using Codex.Domain.Charts;
using Codex.Domain.Music;
using Storyworthtelling.Paper;
using UglyToad.PdfPig;
using Xunit;

namespace Codex.Tests.Charts;

public class ChartDocumentTests
{
    private static readonly SongChart Chart = ChartSamples.Sung() with
    {
        Bass = [new LineNote(0, 16, 43), new LineNote(16, 16, 38)],
        Melody = [new LineNote(32, 8, 67), new LineNote(40, 8, 69)],
        Notes = [new HeardNote(0, 2, 43, 0.7), new HeardNote(4, 5, 67, 0.8)],
    };

    private static readonly TabletPart[] All = Enum.GetValues<TabletPart>();

    private static List<string> Pages(SongChart chart, Lyrics words, params TabletPart[] parts)
    {
        var bound = ChartDocument.Bind(chart, words, "Harbour Light", "Wren Abbott", parts);
        using var pdf = PdfDocument.Open(bound.Pdf);
        Assert.Equal(bound.Pages, pdf.NumberOfPages);
        Assert.All(pdf.GetPages(), page => Assert.Equal((RemarkablePage.Width, RemarkablePage.Height), ((float)page.Width, (float)page.Height)));
        return [.. pdf.GetPages().Select(page => string.Join(' ', page.GetWords().Select(word => word.Text)))];
    }

    [Fact]
    public void EachPartTickedHasItsPagesInOrder()
    {
        var pages = Pages(Chart, ChartSamples.Words(), [.. All.Reverse()]);
        Assert.Equal(5, pages.Count);
        Assert.All(new[] { "Piano score", "Words and chords", "Fingerings", "Bass line", "Alto sax" }.Zip(pages), pair => Assert.Contains(pair.First, pair.Second, StringComparison.Ordinal));
        Assert.All(pages, page => Assert.Contains("Harbour Light", page, StringComparison.Ordinal));
    }

    [Fact]
    public void APartNotTickedHasNoTab()
    {
        var page = Assert.Single(Pages(Chart, ChartSamples.Words(), TabletPart.Chords));
        Assert.DoesNotContain("Fingerings", page, StringComparison.Ordinal);
        Assert.Contains("Key: G", page, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => ChartDocument.Bind(Chart, Lyrics.None, "", "", []));
    }

    [Fact]
    public void ManyPlayersPrintAsASketch()
    {
        var page = Assert.Single(Pages(Sketches.Chart(), Lyrics.None, TabletPart.Piano));
        Assert.Contains("Piano sketch", page, StringComparison.Ordinal);
        Assert.Contains("D minor", page, StringComparison.Ordinal);
        Assert.Contains("Gm", page, StringComparison.Ordinal);
    }

    /// <summary>A verse that doesn't fit under the last one starts the next page, name and all.</summary>
    [Fact]
    public void ASectionIsNeverSplit()
    {
        const int verses = 9, lines = 4;
        var bars = verses * lines * 2;
        var chart = Chart with
        {
            Grid = new BeatGrid([.. Enumerable.Range(0, (bars * 4) + 1).Select(beat => beat * 0.5)], 4),
            Chords = [.. Enumerable.Range(0, bars).Select(bar => new PlacedChord(bar * 4, 4, new Chord(bar % 2 == 0 ? 7 : 2, ChordKind.Major), true, []))],
            Sections = [.. Enumerable.Range(0, verses).Select(verse => new ChartSection(verse * lines * 2, lines * 2, SectionKind.Verse, $"Verse {verse + 1}"))],
        };
        var words = new Lyrics([.. Enumerable.Range(0, verses * lines).Select(line => new LyricLine(TimeSpan.FromSeconds(line * 4), $"sung v{(line / lines) + 1}l{(line % lines) + 1} now"))], true);
        var pages = Pages(chart, words, TabletPart.Chords);
        Assert.True(pages.Count > 1);
        for (var verse = 1; verse <= verses; verse++)
        {
            var on = Assert.Single(pages, page => page.Contains($"Verse {verse}", StringComparison.Ordinal));
            Assert.All(Enumerable.Range(1, lines), line => Assert.Contains($"v{verse}l{line}", on, StringComparison.Ordinal));
        }
    }

    /// <summary>Its lettering has no sharp or flat, so a sign set as text would print as an empty box.</summary>
    [Fact]
    public void NoSignIsSetAsText()
    {
        var bound = ChartDocument.Bind(Chart with { Moved = 1 }, ChartSamples.Words(), "Study in C♯", "Wren Abbott", All);
        using var pdf = PdfDocument.Open(bound.Pdf);
        Assert.All(pdf.GetPages(), page =>
        {
            Assert.DoesNotContain(page.Letters, letter => letter.Value is "♯" or "♭" or "\0" or "\uFFFD");
            Assert.Contains("C sharp", string.Join(' ', page.GetWords().Select(word => word.Text)), StringComparison.Ordinal);
        });
    }
}
