using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The interlinear's pages: rows that fit, lines that are never parted, and the owner's hand where they left it.</summary>
public sealed class InterlinearPagesTests
{
    private static readonly DateOnly Monday = new(2031, 3, 3);

    private static InterlinearWord Hebrew(int i) => new(i % 2 == 0 ? "דָּבָר" : "אוֹר", "davar", i % 3 == 0 ? "and the word" : "a light", "דָּבָר", "noun ms");

    private static InterlinearWord Greek(int i) => new("λόγος,", "logos", i % 4 == 0 ? "the word" : "light", "λόγος", "noun nom sm");

    private static InterlinearVerse Verse(int verse, int hebrew, int greek) => new(verse, [.. Enumerable.Range(0, hebrew).Select(Hebrew)], [.. Enumerable.Range(0, greek).Select(Greek)]);

    private static InterlinearChapter Chapter(params InterlinearVerse[] verses) => new(0, 1, verses);

    private static readonly InterlinearChapter Long = Chapter([.. Enumerable.Range(1, 12).Select(verse => Verse(verse, 9 + verse, 14 + verse))]);

    private static PenStroke Line(float left, float top, float right, float bottom) => new([new PenPoint(left, top), new PenPoint((left + right) / 2, bottom), new PenPoint(right, top)], 1.5f, 0x203060, false);

    private static VerseInk Ink(int verse, float bottom = 18) => new(0, 1, verse, Monday, [Line(4, 6, 180, bottom)]);

    private static (IReadOnlyList<string> Text, PrintedReading Places, byte[] Pdf) Print(TranslationChapter chapter, params PenNote[] notes)
    {
        var own = new OwnReading(new ReadingPlace(0, 1), new ReadingPlace(0, 1), new ReadingPlace(0, 1), []) { Translation = chapter };
        var sheets = new PrayerPages().Compose(new PrayerDocument { Date = Monday, Own = own, Notes = notes });
        using var pdf = PdfDocument.Open(sheets.Pdf);
        return ([.. pdf.GetPages().Select(page => string.Join(' ', page.GetWords().Select(word => word.Text)))], sheets.Readings!, sheets.Pdf);
    }

    [Fact]
    public void EveryVerseIsSetWithLinesToWriteOnAndNothingRunsOffThePage()
    {
        var (_, places, _) = Print(new TranslationChapter(Long, []));

        Assert.Equal(Enumerable.Range(1, 12), places.Pages.SelectMany(page => page.Blocks).Select(block => block.Verse));
        Assert.Equal(Long.Verses.Sum(verse => verse.Hebrew.Count + verse.Greek.Count), places.Pages.SelectMany(page => page.Lines).Sum(line => line.Words.Count));
        Assert.All(places.Pages, page =>
        {
            Assert.Equal(PenKind.Interlinear, page.Kind);
            Assert.All(page.Lines.SelectMany(line => line.Words), word => Assert.InRange(word.Right, word.Left, 418));
            Assert.All(page.Lines, line => Assert.InRange(line.Top + line.Height, 60, 552));
            Assert.All(page.Blocks, block => Assert.InRange(block.Bottom, block.Top + 2 * InterlinearPages.WritingLine, 556));
            // Rows and lines to write on never stand on one another.
            var spans = page.Lines.Select(line => (line.Top, Bottom: line.Top + line.Height)).Concat(page.Blocks.Select(block => (block.Top, block.Bottom))).Order().ToList();
            Assert.All(spans.Zip(spans.Skip(1)), pair => Assert.True(pair.First.Bottom <= pair.Second.Top));
        });
    }

    [Fact]
    public void HebrewRunsFromTheRightAndGreekFromTheLeft()
    {
        var (_, places, _) = Print(new TranslationChapter(Chapter(Verse(1, 3, 3)), []));
        var lines = places.Pages.Single().Lines;

        Assert.True(lines[0].Words[0].Left > lines[0].Words[1].Right);
        Assert.True(lines[1].Words[0].Right < lines[1].Words[1].Left);
        Assert.Equal(4, lines[1].Words[0].Nth); // numbered on from the Hebrew
    }

    [Fact]
    public void TheTitlePageSaysHowFarItIsAndLeadsToTheFirstVerseLeft()
    {
        var (text, places, _) = Print(new TranslationChapter(Long, VerseTranslation.With([], [Ink(1), Ink(2), Ink(3)])));

        Assert.Contains("Hebrew and Septuagint · 3 of 12 verses translated", text[0]);
        Assert.Contains("Genesis 1:4", text[0]);
        Assert.Contains("Where you left off", text[0]);
        var opens = Enumerable.Range(0, text.Count).First(page => text[page].Contains("1:4", StringComparison.Ordinal) && page > 0);
        Assert.Contains($"Where you left off {opens + 1}", text[0]);
        Assert.NotEmpty(places.Pages);
    }

    [Fact]
    public void AVerseCarriedOverThePageSaysSo() =>
        Assert.Contains(Print(new TranslationChapter(Long, [])).Text, page => page.Contains(", continued", StringComparison.Ordinal));

    [Fact]
    public void WhatWasWrittenPrintsWhereItWasAndLeavesRoomForMore()
    {
        var verse = Verse(1, 3, 0);
        Assert.Equal(verse.Lines, InterlinearPages.LinesFor(verse, null));
        Assert.Equal(verse.Lines, InterlinearPages.LinesFor(verse, VerseTranslation.With([], [Ink(1)])[0]));
        Assert.Equal(6, InterlinearPages.LinesFor(verse, VerseTranslation.With([], [Ink(1, 5 * InterlinearPages.WritingLine)])[0]));

        var blank = Print(new TranslationChapter(Chapter(verse), []));
        var written = Print(new TranslationChapter(Chapter(verse), VerseTranslation.With([], [Ink(1)])));
        Assert.Equal(blank.Places.Pages[0].Blocks[0], written.Places.Pages[0].Blocks[0]);
        Assert.True(written.Pdf.Length > blank.Pdf.Length);
    }

    [Fact]
    public void WhatWasWrittenComesBackTheSameWhenItIsReadAgain()
    {
        var (_, places, _) = Print(new TranslationChapter(Long, []));
        var page = places.Pages.First(page => page.Blocks.Any(block => block.Verse == 3));
        var block = page.Blocks.First(block => block.Verse == 3);

        var read = TranslationReader.Read(places, [new PenPage(page.Page, [Line(block.Left + 5, block.Top + 6, block.Left + 90, block.Top + 20)])]);

        Assert.Equal((3, new PenPoint(5, 6)), (read.Single().Verse, read.Single().Strokes[0].Points[0]));
    }

    [Fact]
    public void AMorningTheTranslationsWontOpenSaysSo()
    {
        var (text, _, _) = Print(new TranslationChapter(Long, []) { Unread = true });

        Assert.DoesNotContain("translated", text[0]);
        Assert.Contains("couldn’t be opened this morning", text[1]);
    }
}
