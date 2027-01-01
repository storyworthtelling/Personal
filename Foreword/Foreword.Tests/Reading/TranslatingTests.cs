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
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The owner's own reading after Revelation, morning by morning: the chapter prints until each verse has a translation.</summary>
public sealed class TranslatingTests : IDisposable
{
    private const int Ruth = 7;
    private static readonly DateOnly Day = new(2031, 3, 3);

    private readonly string folder = Path.Combine(Path.GetTempPath(), $"translating-{Guid.NewGuid():n}");
    private readonly Shelves shelves = new();
    private readonly Texts texts = new();
    private readonly Dictionary<int, Drive> drives = [];
    private string passphrase = "one passphrase";
    private OwnReadingState state = new(new ReadingPlace(Ruth, 2)) { Translating = true };

    public TranslatingTests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class Shelves : ILibraryBooks
    {
        public List<LibraryFile> Files { get; } = [];

        private readonly Dictionary<string, byte[]> books = [];

        public Task<IReadOnlyList<LibraryFile>> ListAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<LibraryFile>>([.. Files]);

        public async Task DownloadAsync(string id, Stream to, CancellationToken cancellationToken) => await to.WriteAsync(books[id], cancellationToken);

        public void Add(string id, string name, string genre, string shelf, string author, params BookChapter[] chapters)
        {
            Files.Add(new LibraryFile(id, name, genre, shelf, "1"));
            books[id] = EpubWriter.Write(new ScannedBook(chapters, []), new EpubDetails(id, name, author, DateTimeOffset.UnixEpoch));
        }
    }

    private sealed class Texts : IInterlinearTexts
    {
        public List<int> Prepared { get; } = [];

        public Task<InterlinearChapter?> ChapterAsync(int book, int chapter, CancellationToken cancellationToken) => Task.FromResult<InterlinearChapter?>(new InterlinearChapter(book, chapter,
            [.. new[] { 1, 2 }.Select(verse => new InterlinearVerse(verse, [new InterlinearWord("דָּבָר", "davar", "a word", "דָּבָר", "noun ms")], []))]));

        public Task PrepareAsync(int book, CancellationToken cancellationToken)
        {
            Prepared.Add(book);
            return Task.CompletedTask;
        }
    }

    private sealed class Drive : IDriveTextFile
    {
        public string? Content { get; set; }

        public bool Offline { get; set; }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Offline ? throw new HttpRequestException("no network") : Task.FromResult(Content);

        public Task WriteAsync(string content, CancellationToken cancellationToken)
        {
            Content = Offline ? throw new HttpRequestException("no network") : content;
            return Task.CompletedTask;
        }
    }

    private Drive Of(int book) => drives.TryGetValue(book, out var held) ? held : drives[book] = new Drive();

    private DriveTranslations Kept() => new(Of, () => passphrase);

    private OwnReadings Reader() => new(new StudyLibrary(shelves, () => state, folder, NullLogger<StudyLibrary>.Instance),
        () => state, changed => state = changed, NullLogger<OwnReadings>.Instance, texts, Kept());

    private static VerseInk Ink(int chapter, int verse, DateOnly? date = null) => new(Ruth, chapter, verse, date ?? Day, [new PenStroke([new PenPoint(3, 4), new PenPoint(50, 14)], 1.5f, 0x112233, false)]);

    private static BookChapter Comments(string voice) => new("", "Commentary", [Head("The field (2:1–23)"), Say($"2:1. {voice} on two."), Head("The floor (3:1–18)"), Say($"3:1. {voice} on three.")], []);

    private static BookBlock Say(string text) => new(BlockKind.Paragraph, [new TextPiece(PieceOfText.Words, text)], 0);

    private static BookBlock Head(string text) => new(BlockKind.Section, [new TextPiece(PieceOfText.Words, text)], 0);

    [Fact]
    public async Task OnlyTheTyndalesAndAlterStandBesideItEveryDay()
    {
        shelves.Add("tyndale", "8 · Ruth · Orin Older", "Commentaries", "Tyndale Commentaries", "Orin Older", Comments("Older"));
        shelves.Add("other", "Ruth · Una Other", "Commentaries", "Other, Una", "Una Other", Comments("Other"));
        shelves.Add("alter", "The Hebrew Bible: The Writings", "Bible", "Alter, Robert", "Robert Alter", new BookChapter("", "Ruth 2",
            [new BookBlock(BlockKind.Paragraph, [new TextPiece(PieceOfText.Verse, "1"), new TextPiece(PieceOfText.Words, "An invented line.")], 0)], [])
        { Group = "Ruth", Scripture = new ScriptureChapter(Ruth, 2, [], [new StudyNote("2:1", 1, [Say("An invented note.")])], []) });

        foreach (var day in new[] { Day, Day.AddDays(1) })
        {
            var own = await Reader().ForAsync(day, default);
            Assert.Equal(["Tyndale", "Alter"], own!.Sections.Select(section => section.Label));
            Assert.Equal("His translation and notes on chapter 2", own.Sections[1].About);
            Assert.Equal("Hebrew · 0 of 2 verses translated", own.Translation!.About);
        }
    }

    [Fact]
    public async Task ReadingItDoesNotMoveItAndTranslatingItAllDoes()
    {
        var reader = Reader();
        reader.Landed((await reader.ForAsync(Day, default))!, Day);
        reader.Checked(Day);
        await Kept().KeepAsync([Ink(2, 1)], default);
        Assert.Equal((new ReadingPlace(Ruth, 2), 2), ((await reader.ForAsync(Day.AddDays(1), default)) is { } own ? (own.Place, own.Translation!.FirstLeft ?? 0) : default));

        await Kept().KeepAsync([Ink(2, 2)], default);
        Assert.Equal(new ReadingPlace(Ruth, 3), (await reader.ForAsync(Day.AddDays(2), default))!.Place);
        Assert.Equal((new ReadingPlace(Ruth, 3), true), (state.Place, state.Translating));
        Assert.Contains(Ruth + 1, texts.Prepared);
    }

    [Fact]
    public async Task ItPrintsWhenTheTranslationsWontOpenAndNeverMovesOn()
    {
        await Kept().KeepAsync([Ink(2, 1), Ink(2, 2)], default);
        var before = Of(Ruth).Content;
        passphrase = "another";

        var own = await Reader().ForAsync(Day, default);

        Assert.True(own!.Translation!.Unread);
        Assert.Equal(new ReadingPlace(Ruth, 2), state.Place);
        await Assert.ThrowsAsync<PrayerArchiveLockedException>(() => Kept().KeepAsync([Ink(2, 1)], default));
        Assert.Equal(before, Of(Ruth).Content);

        Of(Ruth).Offline = true;
        Assert.True((await Reader().ForAsync(Day, default))!.Translation!.Unread);
    }

    [Fact]
    public async Task TheChecklistPromisesNoChapter()
    {
        Assert.Equal("Ruth, your translation", await Reader().LineAsync(Day, default));
        state = state with { Off = true };
        Assert.Null(await Reader().LineAsync(Day, default));
    }

    [Fact]
    public async Task TheFileIsSealedAndKeepsTheInkAsItWas()
    {
        await Kept().KeepAsync([Ink(2, 1), Ink(2, 1, Day.AddDays(1))], default);
        await Kept().KeepAsync([Ink(2, 1)], default);

        var verse = Assert.Single((await Kept().LoadAsync(Ruth, default)).Verses);
        Assert.Equal([Day, Day.AddDays(1)], verse.Days.Select(day => day.Date));
        Assert.Equal(new PenPoint(50, 14), verse.Days[0].Strokes[0].Points[1]);
        Assert.Equal(0x112233u, verse.Days[0].Strokes[0].Color);
        Assert.DoesNotContain("strokes", Of(Ruth).Content);
        Assert.Equal("storyworthtelling-foreword-translation-08.json", DriveTranslations.FileName(Ruth));
        Assert.DoesNotContain("112233", verse.ToString());
    }

    private sealed class Notes : IPenNotes
    {
        public Task<PenNotesRead> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(new PenNotesRead(PrayerArchiveStatus.Empty, []));

        public Task AddAsync(IReadOnlyList<PenNote> notes, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RemoveAsync(IReadOnlyList<string> ids, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    // The tablet's own ink on each verse's lines, in its own units from the middle of the page.
    private static RemarkableDoc WrittenOn(PrintedReading printed, params int[] verses)
    {
        const float Unit = (float)InkOnPdf.PointsPerUnit;
        return new RemarkableDoc { Id = "1", Title = "yesterday", PdfBytes = [], Written = [.. from page in printed.Pages from block in page.Blocks where verses.Contains(block.Verse)
            select new WrittenPage(page.Page, new InkPage([new InkStroke([new InkPoint((block.Left + 5 - 222.5f) / Unit, (block.Top + 8) / Unit), new InkPoint((block.Left + 90 - 222.5f) / Unit, (block.Top + 18) / Unit)], 4, new InkColor(0, 0, 0), false)], []))] };
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LastNightsWritingIsKeptAndMovesThisMorningsChapterOn(bool offline)
    {
        var reader = Reader();
        var first = new PrayerPages().Compose(new PrayerDocument { Date = Day, Own = await reader.ForAsync(Day, default) }).Readings!;
        var pen = new ReadingPen(new Notes(), new PrintedReadingFile(Path.Combine(folder, "printed.json")), NullLogger<ReadingPen>.Instance, Kept());
        pen.Landed(first);
        Of(Ruth).Offline = offline;

        var morning = await pen.LookAsync(WrittenOn(first, 1, 2), Day, default);

        // What couldn't be kept is still on the tablet, and the document with it.
        Assert.Equal(!offline, morning.Placed);
        Assert.Empty(morning.Fresh);
        Of(Ruth).Offline = false;
        Assert.Equal(new ReadingPlace(Ruth, offline ? 2 : 3), (await reader.ForAsync(Day.AddDays(1), default))!.Place);
    }
}
