using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The prayer document with a morning's Bible readings bound ahead of it.</summary>
public class ReadingPagesTests
{
    private static readonly DateOnly Day = new(2027, 1, 1);

    private const string Words = "Invented words stand in for the verse and run on long enough to turn a line or two on the page. ";

    private static ScriptureParagraph Prose(int from, int verses) =>
        new(ScriptureStyle.Prose, [.. Enumerable.Range(from, verses).Select(n => new VersePiece($"{n}", Words))]);

    internal static MorningReading Sample(int longVerses = 40) => new(
        "Wellspring", "Beginnings · Winter", "Psalm 1 · Isaiah 1 · John 1:1–18 · Colossians 1:1–8",
        [
            new PrintedPassage("John 1:1–18", true, [Prose(1, 5), Prose(6, 13)]),
            new PrintedPassage("Psalm 1", false,
            [
                new ScriptureParagraph(ScriptureStyle.Heading, [new VersePiece(null, "A song of invention.")]),
                new ScriptureParagraph(ScriptureStyle.Poetry, [new VersePiece("1", "The first line of a poem made up for this page, long enough that it has to turn over once,")]),
                new ScriptureParagraph(ScriptureStyle.PoetryInner, [new VersePiece(null, "and its answer.")]),
                new ScriptureParagraph(ScriptureStyle.Poetry, [new VersePiece("2", "Another stanza opens here.")], Spaced: true),
            ]),
            new PrintedPassage("Isaiah 1", false, [Prose(1, longVerses)]),
        ],
        ["Colossians 1:1–8"], "Sample Translation, copyright its publisher.", ScriptureProblem.None);

    private static PdfDocument Open(MorningReading? reading) =>
        PdfDocument.Open(new MemoryStream(new PrayerPages().Compose(new PrayerDocument { Date = Day, Reading = reading }).Pdf));

    private static string Text(PdfDocument document, int page) => string.Join(" ", document.GetPage(page).GetWords().Select(word => word.Text));

    [Fact]
    public void TheTitlePageNamesEachPartAndThePageItStartsOn()
    {
        using var document = Open(Sample());
        var title = Text(document, 1);

        Assert.Contains("Friday, January 1", title);
        Assert.Contains("Reading and prayer", title);
        Assert.Contains("Psalm 1 · Isaiah 1", title);
        Assert.Contains("Set and delivered by Foreword", title);
        Assert.Contains($"{document.NumberOfPages - 1}", title);
        Assert.Empty(document.GetPage(1).GetImages());
        // Three tabs and two lines, each a link.
        Assert.Equal(5, document.GetPage(1).GetAnnotations().Count(a => a.Action is not null));
    }

    [Fact]
    public void ThePrimaryReadingComesFirstAndTheListAndJournalLast()
    {
        using var document = Open(Sample());
        var first = Text(document, 2);

        Assert.True(first.IndexOf("John 1:1–18", StringComparison.Ordinal) < first.IndexOf("Today’s primary reading", StringComparison.Ordinal) + 40);
        Assert.Contains("Add to the list", Text(document, document.NumberOfPages));
        var before = Text(document, document.NumberOfPages - 2);
        Assert.Contains("Also today, in your own Bible: Colossians 1:1–8", before);
        Assert.Contains("copyright its publisher", before);
        Assert.True(document.NumberOfPages >= 6);
    }

    [Fact]
    public void NothingRunsOffAReadingPageOrIntoItsFolio()
    {
        using var document = Open(Sample());
        var scale = ForewordSheet.Portrait.Scale;
        var right = (ForewordSheet.Portrait.DesignWidth - Storyworthtelling.Paper.Binder.BinderStrip.TabWidth) * scale;
        foreach (var page in document.GetPages().Skip(1).Take(document.NumberOfPages - 3))
        {
            foreach (var word in page.GetWords().Where(w => w.Text.Length > 3 && w.BoundingBox.Left < right))
            {
                Assert.InRange(word.BoundingBox.Left, 54 * scale - 1, right);
                Assert.True(word.BoundingBox.Right <= right && word.BoundingBox.Bottom > 10, $"page {page.Number}: {word.Text}");
            }

            Assert.Equal(3, page.GetAnnotations().Count(a => a.Action is not null));
        }
    }

    [Fact]
    public void WithoutTheWordsThePassagesAreStillNamedAndTheReasonSaid()
    {
        var reading = Sample() with { Passages = [new PrintedPassage("John 1:1–18", true, [])], Problem = ScriptureProblem.NoKey, Copyright = "" };
        using var document = Open(reading);

        Assert.Contains("API.Bible key", Text(document, 2));
        Assert.Contains("John 1:1–18", Text(document, 2));
        Assert.Equal(4, document.NumberOfPages);
    }

    [Fact]
    public void WithNoPlanTheDocumentIsTheListAndTheJournal()
    {
        using var document = Open(null);
        Assert.Equal(2, document.NumberOfPages);
    }

    [Fact]
    public void OnlyTheJournalPageAndWhatWasAddedAfterItAreSentToBeRead()
    {
        var bytes = new PrayerPages().Compose(new PrayerDocument { Date = Day, Reading = Sample() }).Pdf;
        // The tablet's ink is drawn on and any sheet added is put at the end, as the read-back does it.
        using var stream = new MemoryStream(bytes);
        using var marked = PdfReader.Open(stream, PdfDocumentOpenMode.Modify);
        marked.AddPage();
        using var saved = new MemoryStream();
        marked.Save(saved, false);

        using var journal = PdfDocument.Open(new MemoryStream(JournalPage.Of(saved.ToArray())));

        Assert.Equal(2, journal.NumberOfPages);
        Assert.Contains("Add to the list", Text(journal, 1));
        using var plain = PdfDocument.Open(new MemoryStream(JournalPage.Of(new PrayerPages().Compose(new PrayerDocument { Date = Day }).Pdf)));
        Assert.Equal(1, plain.NumberOfPages);
        Assert.Equal([1, 2, 3], JournalPage.Of([1, 2, 3]));
    }

    [Fact]
    public void WriteSample()
    {
        if (Environment.GetEnvironmentVariable("FOREWORD_READING_SAMPLE") is { Length: > 0 } path)
        {
            File.WriteAllBytes(path, new PrayerPages().Compose(new PrayerDocument { Date = Day, Reading = Sample() }).Pdf);
        }
    }
}
