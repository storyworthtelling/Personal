using Codex.Domain.Books;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using Foreword.Infrastructure.Prayer;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging.Abstractions;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Remarkable.Ink;
using Storyworthtelling.Voice;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>What the pen leaves on the reading pages: told by the words it was written at, kept, and printed there again.</summary>
public sealed class PenNotesTests
{
    private static readonly DateOnly Day = new(2027, 1, 1);
    private static readonly int Ruth = BibleCanon.Books.ToList().FindIndex(book => book.Name == "Ruth");
    private static readonly ReadingPlace Place = new(Ruth, 2);

    private const string Sentence = "The barley stood in the long field and the wind went over it all that afternoon. ";

    private static TextPiece Say(string text) => new(PieceOfText.Words, text);

    private static BookBlock Paragraph(params TextPiece[] pieces) => new(BlockKind.Paragraph, pieces, 0);

    private static BookBlock Head(string text) => new(BlockKind.Section, [Say(text)], 0);

    private static readonly OwnSection Chapter = new(OwnSection.Chapter, "Ruth 2", "Ruth 2", "", "Ruth 2",
    [
        new BookChapter("", "Introduction to Ruth", [Paragraph(Say(Sentence + Sentence))], []),
        new BookChapter("", "Ruth 2", [.. Enumerable.Range(0, 3).Select(i => Paragraph(
            [.. Enumerable.Range(i * 5 + 1, 5).SelectMany(verse => new[] { new TextPiece(PieceOfText.Verse, $"{verse}"), Say($"Opening{verse} {Sentence}") })]))], [])
        {
            Scripture = new ScriptureChapter(Ruth, 2, [new VerseReferences(1, "Joel 2:3"), new VerseReferences(7, "Amos 4:9")], [new StudyNote("2:4–6", 4, [Paragraph(Say("A study note. " + Sentence))])], []),
        },
    ], new Dictionary<int, byte[]>()) { Title = "Sample Bible" };

    private static readonly OwnSection Commentary = new("drive-id", "McKnight", "McKnight", "", "McKnight · Ruth 2",
        [new BookChapter("", "Ruth 2:1–23", [Paragraph(Say(Sentence)), Head("Ruth 2:14–16"), Paragraph(Say("Bread. " + Sentence))], [])], new Dictionary<int, byte[]>()) { Title = "Sample Study" };

    private static PrayerSheets Print(IReadOnlyList<PenNote>? notes = null, MorningReading? plan = null, DateOnly? day = null) => new PrayerPages().Compose(new PrayerDocument
    {
        Date = day ?? Day, Reading = plan, Own = new OwnReading(Place, Place, Place with { Day = 2 }, [Chapter, Commentary]), Notes = notes ?? [],
    });

    private static (PrintedPage Page, PrintedLine Line) LineOf(PrintedReading printed, PenKind kind, int verse, int chapterPart = 0) => printed.Pages.Where(page => page.Kind == kind)
        .SelectMany(page => page.Lines.Select(line => (page, line))).First(at => at.line.Part == chapterPart && at.line.Words.Any(word => word.Verse == verse && word.Nth == 0));

    // Two short lines of "handwriting": separate strokes, near each other.
    private static IEnumerable<PenStroke> Handwriting(float left, float top) => from row in Enumerable.Range(0, 2)
        from letter in Enumerable.Range(0, 6)
        select new PenStroke([new(left + letter * 9, top + row * 18), new(left + letter * 9 + 4, top + row * 18 + 11), new(left + letter * 9 + 7, top + row * 18 + 1)], 1.2f, 0, false);

    private static PenStroke Under(PrintedLine line, PrintedWord from, PrintedWord to)
    {
        var y = line.Top + line.Baseline + 3;
        return new([new(from.Left, y), new((from.Left + to.Right) / 2, y + 1), new(to.Right, y)], 1.5f, 0, false);
    }

    private static IReadOnlyList<PenNote> Write(PrintedReading printed, params (int Page, IEnumerable<PenStroke> Strokes)[] pages) =>
        PenReader.Read(printed, pages.Select(page => new PenPage(page.Page, [.. page.Strokes])));

    [Fact]
    public void WritingInTheMarginIsKeptWithTheVerseBesideItAndPrintsThereAgainSmallerAndDated()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 7);

        var note = Assert.Single(Write(first.Readings!, (page.Page, Handwriting(line.Right + 20, line.Top + line.Height / 2 - 10))));

        Assert.False(note.OnText);
        Assert.Equal(line.At, note.At);
        Assert.Equal($"Ruth 2:{line.At.Verse}", note.Place);
        Assert.Equal(12, note.Strokes.Count);

        var again = Print([note], day: Day.AddDays(400));
        using var pdf = PdfDocument.Open(again.Pdf);
        var (next, beside) = LineOf(again.Readings!, PenKind.Bible, 7);
        var ink = Ink(pdf, next.Page);
        Assert.Equal(12, ink.Count);
        Assert.All(ink, stroke => Assert.InRange(stroke.Left, beside.Right, 445));
        Assert.Equal(beside.Top, ink.Min(stroke => stroke.Top), 4.0);
        Assert.InRange(ink.Max(stroke => stroke.Right) - ink.Min(stroke => stroke.Left), 30, 45); // 52 across as it was written
        Assert.Contains("Jan 1, 2027", Text(pdf, next.Page));
    }

    [Fact]
    public void TheCrossReferencesMoveToTheChaptersEndOnlyWhenTheMarginIsWrittenIn()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 7);
        var note = Write(first.Readings!, (page.Page, Handwriting(line.Right + 20, line.Top)));
        var mark = Write(first.Readings!, (page.Page, [Under(line, line.Words[1], line.Words[3])]));

        static double Of(PrayerSheets sheets, string word)
        {
            using var pdf = PdfDocument.Open(sheets.Pdf);
            return pdf.GetPages().SelectMany(p => p.GetWords()).First(w => w.Text == word).BoundingBox.Left;
        }

        Assert.True(Of(first, "Amos") > line.Right);
        Assert.True(Of(Print(mark), "Amos") > line.Right);
        Assert.True(Of(Print(note), "Amos") < line.Right);
        using var moved = PdfDocument.Open(Print(note).Pdf);
        Assert.Contains("Cross-references", string.Join(' ', moved.GetPages().Select(p => Text(p))));
        // The study notes after them are counted as they were, so a mark on one still finds its word.
        var study = Print(note).Readings!.Pages.SelectMany(p => p.Lines).Last(l => l.Place == "Notes on 2:4–6");
        Assert.Equal(first.Readings!.Pages.SelectMany(p => p.Lines).Last(l => l.Place == "Notes on 2:4–6").At, study.At);
    }

    [Fact]
    public void AnUnderlineGoesBackUnderItsOwnWords()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 12);
        var note = Assert.Single(Write(first.Readings!, (page.Page, [Under(line, line.Words[1], line.Words[2])])));
        Assert.True(note.OnText);
        Assert.Equal(new WordPlace(line.Words[1].Verse, line.Words[1].Nth), note.At);

        // A note above it moves everything down the page.
        var (top, opening) = LineOf(first.Readings!, PenKind.Bible, 1);
        var beside = Write(first.Readings!, (top.Page, Handwriting(opening.Right + 20, opening.Top)));
        var again = Print([note, .. beside]);
        using var pdf = PdfDocument.Open(again.Pdf);
        var (next, moved) = LineOf(again.Readings!, PenKind.Bible, 12);
        var word = moved.Words.First(w => w.Verse == note.At.Verse && w.Nth == note.At.Nth);

        var ink = Assert.Single(Ink(pdf, next.Page), stroke => stroke.Left < moved.Right && Math.Abs(stroke.Left - word.Left) < 1.5);
        Assert.Equal(moved.Top + moved.Baseline + 3, ink.Top, 1.0);
    }

    [Fact]
    public void ACircleOnTheWordsIsAMarkAndTheHighlighterIsToo()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 3);
        var word = line.Words[2];
        var circle = new PenStroke([.. Enumerable.Range(0, 20).Select(i => new PenPoint(
            (word.Left + word.Right) / 2 + MathF.Cos(i / 3f) * (word.Right - word.Left) / 2, line.Top + line.Height / 2 + MathF.Sin(i / 3f) * 9))], 1, 0, false);
        var yellow = new PenStroke([new(line.Words[4].Left, line.Top + 8), new(line.Words[4].Right, line.Top + 8)], 12, 0xFBF719, true);

        var notes = Write(first.Readings!, (page.Page, [circle, yellow]));

        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.True(note.OnText));
        Assert.Equal([line.Words[4].Nth, word.Nth], notes.Select(note => note.At.Nth));
    }

    [Fact]
    public void TwoNotesApartAreTwoAndASpeckIsNone()
    {
        var first = Print();
        var page = LineOf(first.Readings!, PenKind.Bible, 3).Page;
        var right = page.Lines[0].Right + 20;

        var notes = Write(first.Readings!, (page.Page, [.. Handwriting(right, 120), .. Handwriting(right, 300), new PenStroke([new(right, 450), new(right + 1, 451)], 1, 0, false)]));

        Assert.Equal(2, notes.Count);
        Assert.Equal(notes.Select(note => note.Id), Write(first.Readings!, (page.Page, [.. Handwriting(right, 120), .. Handwriting(right, 300)])).Select(note => note.Id));
    }

    [Fact]
    public void ANoteOnACommentaryIsKeptWithThePassageItIsAboutAndOnlyPrintsInThatBook()
    {
        var first = Print();
        var page = first.Readings!.Pages.First(p => p.Kind == PenKind.Commentary);
        var last = page.Lines.Last(line => line.Words.Count > 0);
        var note = Assert.Single(Write(first.Readings!, (page.Page, Handwriting(last.Right + 20, last.Top))));

        Assert.Equal("McKnight on 2:14", note.Place);
        Assert.Single(PenNote.For([note], PenKind.Commentary, "Sample Study", Ruth, 2));
        Assert.Empty(PenNote.For([note], PenKind.Commentary, "Another", Ruth, 2));
        Assert.Empty(PenNote.For([note], PenKind.Bible, "Sample Bible", Ruth, 2));
        Assert.Empty(PenNote.For([note], PenKind.Commentary, "Sample Study", Ruth, 3));
    }

    [Fact]
    public void ANoteOnAPlansPassageComesBackBesideTheSameVerse()
    {
        var plan = ReadingPagesTests.Sample();
        var first = Print(plan: plan);
        var page = first.Readings!.Pages.First(p => p.Kind == PenKind.Plan);
        var line = page.Lines.First(l => l.At.Verse == 5);
        // There is no margin there, so it is written over the page's own white.
        var note = Assert.Single(Write(first.Readings!, (page.Page, Handwriting(60, line.Top + 2))));

        Assert.Equal("John 1:5", note.Place);
        Assert.False(note.OnText);
        var john = BibleCanon.Books.ToList().FindIndex(book => book.Name == "John");
        Assert.Single(PenNote.For([note], PenKind.Bible, "Any Bible", john, 1));
    }

    [Fact]
    public void AMarginFullOfNotesStillPrintsEveryOneOnThePage()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 7);
        var all = Enumerable.Range(0, 30).SelectMany(day => Write(first.Readings! with { Date = Day.AddDays(day) }, (page.Page, Handwriting(line.Right + 20, line.Top)))).ToList();

        var again = Print(all);
        using var pdf = PdfDocument.Open(again.Pdf);
        var places = again.Readings!.Pages.Where(p => p.Kind == PenKind.Bible).SelectMany(p => Ink(pdf, p.Page)).ToList();

        Assert.Equal(30 * 12, places.Count);
        Assert.All(places, stroke => Assert.InRange(stroke.Bottom, 0, 560));
        Assert.All(places, stroke => Assert.InRange(stroke.Right - stroke.Left, 3, 6)); // none shrunk away
    }

    // Set FOREWORD_SAMPLE_PEN to a file name to look at the pages.
    [Fact]
    public void ASampleToLookAt()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 1);
        var (low, under) = LineOf(first.Readings!, PenKind.Bible, 7);
        var notes = Write(first.Readings!, (page.Page, [.. Handwriting(line.Right + 20, line.Top + 12), .. Handwriting(under.Right + 22, under.Top + 3), Under(under, under.Words[1], under.Words[4])]));
        var again = Print(notes);
        Assert.Equal(3, notes.Count);
        if (Environment.GetEnvironmentVariable("FOREWORD_SAMPLE_PEN") is { Length: > 0 } path)
        {
            File.WriteAllBytes(path, again.Pdf);
        }
    }

    [Fact]
    public void ANoteSaysNothingOfItself() => Assert.Equal(PenNote.Withheld, $"{Written()[0]}");

    [Fact]
    public void TheFileGivesBackWhatWasWritten()
    {
        var notes = Written();
        var back = PenNotesCodec.Read(PenNotesCodec.Write(notes));

        Assert.Equal(notes.Select(note => note with { Strokes = [] }).Select(Told), back.Select(note => note with { Strokes = [] }).Select(Told));
        foreach (var (was, now) in notes.SelectMany(n => n.Strokes).Zip(back.SelectMany(n => n.Strokes)))
        {
            Assert.Equal((was.Width, was.Color, was.IsHighlighter, was.Points.Count), (now.Width, now.Color, now.IsHighlighter, now.Points.Count));
            Assert.All(was.Points.Zip(now.Points), point => Assert.True(MathF.Abs(point.First.X - point.Second.X) < 0.06f && MathF.Abs(point.First.Y - point.Second.Y) < 0.06f));
        }

        Assert.Throws<FormatException>(() => PenNotesCodec.Read("{\"v\":1,\"notes\":[{}]}"));
        Assert.Throws<FormatException>(() => PenNotesCodec.Read("nonsense"));
        Assert.True(PenNotesCodec.IsNewer("{\"v\":2}"));
        Assert.False(PenNotesCodec.IsNewer(PenNotesCodec.Write(notes)));

        static string Told(PenNote note) => string.Join('|', note.Id, note.Date, note.Kind, note.Source, note.Book, note.Chapter, note.Part, note.At, note.OnText, note.Place);
    }

    private sealed class Drive : IDriveTextFile
    {
        public string? Content { get; set; }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

        public Task WriteAsync(string content, CancellationToken cancellationToken)
        {
            Content = content;
            return Task.CompletedTask;
        }
    }

    private static List<PenNote> Written()
    {
        var first = Print();
        var (page, line) = LineOf(first.Readings!, PenKind.Bible, 7);
        return [.. Write(first.Readings!, (page.Page, [.. Handwriting(line.Right + 20, line.Top), Under(line, line.Words[1], line.Words[2])]))];
    }

    [Fact]
    public async Task TheFileIsSealedKeepsEachOnceAndIsNeverWrittenOverWhenItWontOpen()
    {
        var drive = new Drive();
        var notes = Written();
        var kept = new DrivePenNotes(drive, () => "one passphrase");
        await kept.AddAsync(notes, default);
        await kept.AddAsync(notes, default);

        Assert.DoesNotContain("Ruth", drive.Content);
        Assert.Equal(notes.Select(note => note.Id), (await kept.LoadAsync(default)).Notes.Select(note => note.Id));

        var before = drive.Content;
        var other = new DrivePenNotes(drive, () => "another");
        Assert.Equal(PrayerArchiveStatus.WrongPassphrase, (await other.LoadAsync(default)).Status);
        await Assert.ThrowsAsync<PrayerArchiveLockedException>(() => other.AddAsync(notes, default));
        await Assert.ThrowsAsync<PrayerArchiveLockedException>(() => new DrivePenNotes(drive, () => "").AddAsync(notes, default));
        Assert.Equal(before, drive.Content);

        await kept.RemoveAsync([notes[0].Id], default);
        Assert.Equal(notes.Skip(1).Select(note => note.Id), (await kept.LoadAsync(default)).Notes.Select(note => note.Id));
    }

    [Fact]
    public async Task TheTabletsOwnInkIsReadByWhereItWasPrintedAndLeftThereWhenThatIsNotKnown()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():n}.json");
        try
        {
            var first = Print();
            var (page, line) = LineOf(first.Readings!, PenKind.Bible, 7);
            const float Unit = (float)InkOnPdf.PointsPerUnit;
            var ink = Handwriting(line.Right + 20, line.Top).Select(stroke => new InkStroke([.. stroke.Points.Select(point => new InkPoint((point.X - 222.5f) / Unit, point.Y / Unit))], 4, new InkColor(0, 0, 0), false));
            var doc = new RemarkableDoc { Id = "1", Title = "yesterday", PdfBytes = first.Pdf, Written = [new WrittenPage(page.Page, new InkPage([.. ink], []))] };
            var notes = new DrivePenNotes(new Drive(), () => "one passphrase");
            var pen = new ReadingPen(notes, new PrintedReadingFile(path), NullLogger<ReadingPen>.Instance);

            var lost = await pen.LookAsync(doc, Day, default);
            Assert.False(lost.Placed);
            Assert.False(await pen.KeepAsync(lost, default));

            pen.Landed(first.Readings!);
            pen.Landed(first.Readings! with { Date = Day.AddDays(1) });
            var found = await pen.LookAsync(doc, Day, default);
            Assert.Equal(line.At, Assert.Single(found.Fresh).At);
            Assert.Single(found.Kept);
            Assert.True(await pen.KeepAsync(found, default));
            Assert.Single((await notes.LoadAsync(default)).Notes);
            // A second delivery the same day finds it kept already.
            Assert.Single((await pen.LookAsync(doc, Day, default)).Kept);

            Assert.Same(PenMorning.None.Fresh, PenMorning.None.Kept);
            Assert.True((await pen.LookAsync(null, Day, default)).Placed);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void ThePhoneShowsAChapterAtATime()
    {
        var notes = Written();
        Assert.Equal("1 note and 1 mark on one chapter", PenWords.Line(notes));
        Assert.Equal("What you write on the reading pages is kept here", PenWords.Line([]));

        List<PenNote> two = [.. notes, notes[0] with { Id = "later", Chapter = 3, Date = Day.AddDays(2), OnText = false, Place = "Ruth 3:2" }];
        Assert.Equal(["Ruth 3, 1 note", "Ruth 2, 1 note and 1 mark"], PenWords.Chapters(two).Select(PenWords.Choice));
        var rows = PenWords.Rows(two, PenWords.Chapters(two)[1]);
        Assert.StartsWith("Ruth 2:", rows[0].Title);
        Assert.Equal(["Fri, Jan 1, 2027", "Fri, Jan 1, 2027"], rows.Select(row => row.About));
        Assert.Equal("1 mark on the words", rows[1].Title);
        Assert.Empty(rows[1].Strokes);
    }

    private sealed record Stroked(double Left, double Right, double Top, double Bottom);

    // The owner's strokes are the only black ones on a page; the frame's lines are in the paper's own inks.
    private static List<Stroked> Ink(PdfDocument pdf, int page) => [.. pdf.GetPage(page + 1).Paths
        .Where(path => path.IsStroked && path.StrokeColor?.ToRGBValues() is (0, 0, 0) && path.GetBoundingRectangle() is not null)
        .Select(path => path.GetBoundingRectangle()!.Value)
        .Select(box => new Stroked(box.Left, box.Right, 594 - box.Top, 594 - box.Bottom))];

    private static string Text(PdfDocument pdf, int page) => Text(pdf.GetPage(page + 1));

    private static string Text(Page page) => string.Join(' ', page.GetWords().Select(word => word.Text));
}
