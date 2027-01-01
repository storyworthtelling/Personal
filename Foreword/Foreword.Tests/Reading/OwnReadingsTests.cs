using Codex.Domain.Books;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using Foreword.Infrastructure.Pdf;
using Foreword.Infrastructure.Reading;
using Microsoft.Extensions.Logging.Abstractions;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The owner's own reading out of a Library of invented books, from Drive's folders to the page.</summary>
public sealed class OwnReadingsTests : IDisposable
{
    private const int Ruth = 7;
    private static readonly DateOnly Day = new(2027, 1, 4);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"library-{Guid.NewGuid():n}");
    private readonly Shelves shelves = new();
    private OwnReadingState state = new(new ReadingPlace(Ruth, 2));

    public void Dispose()
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Shelves : ILibraryBooks
    {
        public List<LibraryFile> Files { get; } = [];

        public Dictionary<string, byte[]> Books { get; } = [];

        public List<string> Downloads { get; } = [];

        public bool Offline { get; set; }

        public Task<IReadOnlyList<LibraryFile>> ListAsync(CancellationToken cancellationToken) =>
            Offline ? throw new HttpRequestException("no network") : Task.FromResult<IReadOnlyList<LibraryFile>>([.. Files]);

        public async Task DownloadAsync(string id, Stream to, CancellationToken cancellationToken)
        {
            if (Offline)
            {
                throw new HttpRequestException("no network");
            }

            Downloads.Add(id);
            await to.WriteAsync(Books[id], cancellationToken);
        }

        public void Add(string id, string name, string genre, string shelf, string author, params BookChapter[] chapters)
        {
            Files.Add(new LibraryFile(id, name, genre, shelf, "1"));
            Books[id] = EpubWriter.Write(new ScannedBook(chapters, []), new EpubDetails(id, name, author, DateTimeOffset.UnixEpoch));
        }
    }

    private OwnReadings Reader() => new(
        new StudyLibrary(shelves, () => state, folder, NullLogger<StudyLibrary>.Instance), () => state, changed => state = changed, NullLogger<OwnReadings>.Instance);

    private const string Sentence = "Invented words fill the page where the book’s own would stand, and there are enough of them to turn a line. ";

    private static TextPiece Words(string text) => new(PieceOfText.Words, text);

    private static BookBlock Say(string text, int times = 1) => new(BlockKind.Paragraph, [Words(text + " " + string.Concat(Enumerable.Repeat(Sentence, times)))], 0);

    private static BookBlock Head(string text) => new(BlockKind.Section, [Words(text)], 0);

    private static BookChapter Scripture(int chapter) => new("", $"Ruth {chapter}",
        [new BookBlock(BlockKind.Paragraph, [.. Enumerable.Range(1, 12).SelectMany(verse => new[] { new TextPiece(PieceOfText.Verse, $"{verse}"), Words(Sentence) })], 0)], [])
    {
        Group = "Ruth",
        Scripture = new ScriptureChapter(Ruth, chapter, [new VerseReferences(1, "Joel 2:3"), new VerseReferences(4, "Amos 5:1; Micah 2:2")],
            [new StudyNote($"{chapter}:1", 1, [Say("A study note.")])], [new BookArticle("Gleaning", [Say("An article.", 3)])]),
    };

    private void Bible() => shelves.Add("bible", "The Sample Fire Bible", "Bible", "", "", new BookChapter("", "Introduction to Ruth", [Say("Before it opens.")], []) { Group = "Ruth" }, Scripture(1), Scripture(2), Scripture(3));

    private static BookChapter[] Comments(string voice, string year, int length = 4) =>
    [
        new("", "Copyright", [Say($"© {voice} {year}")], []),
        new("", "Commentary", [Head("Bethlehem (1:1–22)"), Say($"1:1. {voice} on one.", length), Head("The field (2:1–23)"), Say($"2:1. {voice} on two.", length), Head("The floor (3:1–18)"), Say($"3:1. {voice} on three.", length)], []),
    ];

    private void Everything()
    {
        Bible();
        shelves.Add("wright", "Ruth for Everyone", "Bible study", "Testament for Everyone", "Tom Wright", Comments("Wright", "2004"));
        shelves.Add("mcknight", "Ruth", "Bible study", "Everyday Bible Study", "Scot McKnight", Comments("McKnight", "2022"));
        shelves.Add("newer", "8 · Ruth · Lena Newer", "Commentaries", "Tyndale Commentaries", "Lena Newer", Comments("Newer", "2018"));
        shelves.Add("older", "8 · Ruth · Orin Older", "Commentaries", "Tyndale Commentaries", "Orin Older", Comments("Older", "1968"));
        shelves.Add("novel", "Ruth", "Fiction", "Vale, Ada", "Ada Vale", new BookChapter("1", "Two", [Say("A story.")], []));
    }

    [Fact]
    public async Task TheFirstDayIsTheChapterThenItsCommentariesAndTheSecondTheRest()
    {
        Everything();
        var reader = Reader();
        var one = await reader.ForAsync(Day, default);

        Assert.Equal(["Ruth 2", "McKnight", "Tyndale"], one!.Sections.Select(section => section.Label));
        Assert.Equal(["The Sample Fire Bible, with its notes", "Everyday Bible Study on chapter 2", "Older on chapter 2"], one.Sections.Select(section => section.About));
        Assert.Equal(["2:1. Older on two."], one.Sections[2].Chapters.SelectMany(chapter => chapter.Blocks).Select(block => block.Text.Replace(Sentence, "").Trim()));
        Assert.Equal("Ruth 2, day one", one.Place.Line);

        reader.Landed(one, Day);
        reader.Checked(Day);
        Assert.Equal(new ReadingPlace(Ruth, 2, 2), state.Place);
        var two = await reader.ForAsync(Day.AddDays(1), default);
        Assert.Equal(["Wright", "Tyndale"], two!.Sections.Select(section => section.Label));
        Assert.Equal("Newer on chapter 2", two.Sections[1].About);

        reader.Landed(two, Day.AddDays(1));
        reader.Checked(Day.AddDays(1));
        Assert.Equal(new ReadingPlace(Ruth, 3), state.Place);
        // Each came down once, and the novel never.
        Assert.Equal(["bible", "mcknight", "newer", "older", "wright"], shelves.Downloads.Order());
    }

    [Fact]
    public async Task AnUncheckedBoxPrintsTheSameAgain()
    {
        Everything();
        var reader = Reader();
        reader.Landed((await reader.ForAsync(Day, default))!, Day);

        Assert.Equal("Ruth 2, day one", (await reader.ForAsync(Day.AddDays(1), default))!.Place.Line);
    }

    [Fact]
    public async Task WithOnlyTheBibleScannedEveryDayIsAChapter()
    {
        Bible();
        state = new OwnReadingState(new ReadingPlace(Ruth, 1));
        var reader = Reader();
        var reading = await reader.ForAsync(Day, default);

        // A book opens with its introduction.
        Assert.Equal(["Introduction to Ruth", "Ruth 1"], Assert.Single(reading!.Sections).Chapters.Select(chapter => chapter.Name));
        Assert.Equal(new ReadingPlace(Ruth, 2), reading.Next);
    }

    [Fact]
    public async Task ASecondDayWithNothingLeftGoesOnToTheNextChapter()
    {
        Bible();
        state = new OwnReadingState(new ReadingPlace(Ruth, 2, 2));
        var reader = Reader();
        var reading = await reader.ForAsync(Day, default);

        Assert.Equal("Ruth 3, day one", reading!.Place.Line);
        reader.Landed(reading, Day);
        reader.Checked(Day);
        Assert.Equal(new ReadingPlace(Ruth, 4), state.Place);
    }

    [Fact]
    public async Task NothingScannedOrNoPlaceIsNoReading()
    {
        Assert.Null(await Reader().ForAsync(Day, default));
        Bible();
        state = new OwnReadingState(new ReadingPlace(0, 1));
        Assert.Null(await Reader().ForAsync(Day, default));
        state = new OwnReadingState(new ReadingPlace(Ruth, 2), Off: true);
        Assert.Null(await Reader().ForAsync(Day, default));
    }

    [Fact]
    public async Task AMorningWithoutDriveReadsWhatIsOnThePhone()
    {
        Everything();
        await Reader().ForAsync(Day, default);
        shelves.Offline = true;

        Assert.Equal(["Ruth 2", "McKnight", "Tyndale"], (await Reader().ForAsync(Day, default))!.Sections.Select(section => section.Label));
    }

    [Fact]
    public async Task ACommentaryWhoseTitleDoesntSayIsOpenedAndAskedAboutOnlyWhenItCantBeTold()
    {
        shelves.Add("told", "The Kindness of the Harvest", "Commentaries", "Vale, Ada", "Ada Vale", new BookChapter("", "Commentary", [Head("Ruth 1:1–22"), Head("Ruth 2:1–23"), Say("On two."), Head("Ruth 3:1–18")], []));
        shelves.Add("untold", "A Harvest Commentary", "Commentaries", "Lind, Mara", "Mara Lind", new BookChapter("", "One", [Say("No passage is named.")], []));
        var reader = Reader();
        var plan = await reader.PlanAsync(new ReadingPlace(Ruth, 2), default);

        Assert.Equal("told", Assert.Single(plan.Days.One.Concat(plan.Days.Two)).Book.Id);
        Assert.Equal("untold", Assert.Single(plan.Unplaced).Id);
        state = state.Name("untold", [Ruth]);
        plan = await reader.PlanAsync(new ReadingPlace(Ruth, 2), default);
        Assert.Empty(plan.Unplaced);
        Assert.Equal("untold", Assert.Single(plan.Silent).Id);
    }

    [Fact]
    public async Task AMovedBookIsReadOnTheOtherDay()
    {
        Everything();
        state = state.Move(Ruth, "wright", 1);
        var plan = await Reader().PlanAsync(new ReadingPlace(Ruth, 3), default);

        Assert.Contains("wright", plan.Days.One.Select(book => book.Book.Id));
        Assert.All(plan.Days.One, book => Assert.True(book.Pages > 0));
        Assert.True(plan.ChapterPages > 0);
    }

    [Fact]
    public async Task ThePhoneSaysWhatIsScannedAndWhereItIsRead()
    {
        Everything();
        var plan = await Reader().PlanAsync(new ReadingPlace(Ruth, 2), default);

        Assert.Equal("Day one of two. It moves on when you check Read Bible.", ReadingWords.Where(plan));
        Assert.Equal("Wright, 1 page · Tyndale, Newer, 1 page", ReadingWords.Day(plan, 2));
        Assert.Equal("Everything is scanned", ReadingWords.Status(plan));
        Assert.Equal(["The Sample Fire Bible: The text and its notes, 2 pages", "McKnight: 1 page", "Tyndale, Older: The older one, 1 page"], ReadingWords.Rows(plan, 1).Select(row => $"{row.Name}: {row.About}"));
        Assert.Equal(["Wright: 1 page", "Tyndale, Newer: The newer one, 1 page"], ReadingWords.Rows(plan, 2).Select(row => $"{row.Name}: {row.About}"));
    }

    [Fact]
    public async Task ThePhoneSaysWhatIsNotScanned()
    {
        var plan = await Reader().PlanAsync(new ReadingPlace(BibleCanon.Books.Count - 1, 1), default);

        Assert.StartsWith("Nothing is scanned", ReadingWords.Where(plan));
        Assert.Equal("4 not scanned yet", ReadingWords.Status(plan));
        Assert.Equal(["Your Bible", "McKnight"], ReadingWords.Rows(plan, 1).Select(row => row.Name));
        Assert.Equal(["Wright", "Tyndale"], ReadingWords.Rows(plan, 2).Select(row => row.Name));
        // The books of the Old Testament have only a Tyndale to wait for.
        Assert.Equal("2 not scanned yet", ReadingWords.Status(await Reader().PlanAsync(new ReadingPlace(0, 1), default)));
    }

    [Fact]
    public async Task TheChecklistNamesThePlaceOrThePlansReading()
    {
        Bible();
        var own = await Reader().ForAsync(Day, default);
        var plan = new PlanDay("Wellspring", "", [new PlannedReading("Psalm 1", null, true)]);

        Assert.Equal("Ruth 2, day one", ReadBible.Line(plan, own.Place.Line)!.Value.Note);
        Assert.Equal(plan.PrimaryLine, ReadBible.Line(plan, null)!.Value.Note);
        Assert.Null(ReadBible.Line(null, null));
    }

    [Fact]
    public async Task ItIsBoundBetweenThePlansReadingsAndTheList()
    {
        Everything();
        var own = await Reader().ForAsync(Day, default);
        using var pdf = PdfDocument.Open(new PrayerPages().Compose(new PrayerDocument { Date = Day, Reading = ReadingPagesTests.Sample(), Own = own }).Pdf);
        string Text(int page) => string.Join(' ', pdf.GetPage(page).GetWords().Select(word => word.Text));

        var title = Text(1);
        foreach (var line in new[] { "Wellspring", "The Sample Fire Bible, with its notes", "Everyday Bible Study on chapter 2", "Older on chapter 2", "The list and the journal" })
        {
            Assert.Contains(line, title);
        }

        // Six tabs, and a line of the contents for each part.
        Assert.Equal(6 + 5, pdf.GetPage(1).GetAnnotations().Count(a => a.Action is not null));
        var chapter = Enumerable.Range(2, pdf.NumberOfPages - 1).First(page => Text(page).Contains("Joel 2:3"));
        Assert.Contains($"{chapter}", title);
        Assert.Contains("Notes on Ruth 2", Text(chapter) + Text(chapter + 1) + Text(chapter + 2));
        Assert.Contains("Add to the list", Text(pdf.NumberOfPages));
        Assert.Contains("Older on two.", string.Join(' ', Enumerable.Range(chapter, pdf.NumberOfPages - chapter).Select(Text)));

        // A morning with no plan still has a title page.
        using var alone = PdfDocument.Open(new PrayerPages().Compose(new PrayerDocument { Date = Day, Own = own }).Pdf);
        Assert.Equal(5 + 4, alone.GetPage(1).GetAnnotations().Count(a => a.Action is not null));
    }

    [Theory]
    [InlineData("7 · 1 Corinthians · Orin Older", "Bible commentaries", "Tyndale New Testament Commentaries", CommentaryKind.Tyndale, "1 Corinthians", "Orin Older")]
    [InlineData("Paul for Everyone: 1 Corinthians", "Bible study", "Wright, N. T.", CommentaryKind.Wright, "Paul for Everyone: 1 Corinthians", "N. T. Wright")]
    [InlineData("1 Corinthians", "Religion", "McKnight, Scot", CommentaryKind.McKnight, "1 Corinthians", "Scot McKnight")]
    [InlineData("A Creed", "Religion", "McKnight, Scot", null, "A Creed", "Scot McKnight")]
    [InlineData("Boats for Everyone", "Sailing", "", null, "Boats for Everyone", "")]
    [InlineData("Ruth", "Fiction", "Vale, Ada", null, "Ruth", "Ada Vale")]
    [InlineData("Genesis", "Bible", "Alder, Rowan", CommentaryKind.Other, "Genesis", "Rowan Alder")]
    public void ANameAndItsShelfSayWhatABookIs(string name, string genre, string shelf, CommentaryKind? kind, string title, string author)
    {
        var read = LibraryName.Of(name, genre, shelf);

        Assert.Equal((kind, title, author, false), (read.Kind, read.Title, read.Author, read.IsBible));
    }

    [Theory]
    [InlineData("First published 1958. Second edition 1985. © Orin Older 1958, 1985", 1958)]
    [InlineData("Copyright © 2018 by Lena Newer. ISBN 978-0-00-000000-0", 2018)]
    [InlineData("The harbor froze in 1911.", null)]
    public void ACopyrightPageDatesABook(string text, int? year) => Assert.Equal(year, CopyrightPage.Year(text));
}
