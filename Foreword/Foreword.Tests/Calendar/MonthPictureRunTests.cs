using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Calendar;
using SkiaSharp;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>One month's painting, end to end over fakes.</summary>
public class MonthPictureRunTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private sealed class FakeCalendar(params CalendarEvent[] events) : IGoogleCalendarClient
    {
        public bool Fails { get; init; }
        public (DateOnly, DateOnly)? Asked { get; private set; }

        public Task<CalendarRead> GetEventsInRange(DateOnly start, DateOnly end)
        {
            Asked = (start, end);
            if (Fails) throw new HttpRequestException("calendar down");
            return Task.FromResult(new CalendarRead(events, []));
        }

        public Task<CalendarRead> GetEventsForDay(DateOnly date) => throw new NotSupportedException();
        public Task AddEvent(CalendarEvent calendarEvent) => throw new NotSupportedException();
        public Task<string> EnsureCalendar(string summary) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<string, string>> ListCalendars() => throw new NotSupportedException();
    }

    private sealed class FakeSubjects(params string[] subjects) : IMonthSubjectReader
    {
        public IReadOnlyList<string>? Titles { get; private set; }

        public Task<IReadOnlyList<string>> Read(DateOnly today, IReadOnlyList<string> titles, CancellationToken cancellationToken)
        {
            Titles = titles;
            return Task.FromResult<IReadOnlyList<string>>(subjects);
        }
    }

    private sealed class FakePainter(byte[]? picture, string why = "") : IMonthPainter
    {
        public string? Prompt { get; private set; }

        public Task<MonthPainting> Paint(string prompt, CancellationToken cancellationToken)
        {
            Prompt = prompt;
            return Task.FromResult(picture is null ? MonthPainting.Refused(why) : MonthPainting.Of(picture));
        }
    }

    private sealed class FakeBackup(byte[]? held = null) : IMonthPictureBackup
    {
        public List<string> Kept { get; } = [];
        public bool KeepFails { get; init; }

        public Task<byte[]?> Find(string month, CancellationToken cancellationToken) => Task.FromResult(held);

        public Task Keep(string month, byte[] picture, CancellationToken cancellationToken)
        {
            if (KeepFails) throw new HttpRequestException("drive down");
            Kept.Add(month);
            return Task.CompletedTask;
        }
    }

    private static byte[] Png(int width = 1200, int height = 800)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Bisque);
        using var image = SKImage.FromBitmap(bitmap);
        return image.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    private static string Folder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "month-picture-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static CalendarEvent Recital() => new() { Title = "Piano recital", Start = new DateTime(2026, 12, 3, 15, 0, 0), End = new DateTime(2026, 12, 3, 16, 0, 0) };

    [Fact]
    public async Task ThePictureIsPaintedFromTheMonthsSubjectsKeptSmallerAndBackedUp()
    {
        var folder = Folder();
        var calendar = new FakeCalendar(Recital());
        var subjects = new FakeSubjects("a piano recital", "Christmas");
        var painter = new FakePainter(Png());
        var backup = new FakeBackup();
        var lines = new List<string>();

        var outcome = await new MonthPictureRun(calendar, subjects, painter, new MonthPictureShelf(folder), backup, lines.Add)
            .RunAsync(Today, CancellationToken.None);

        Assert.True(outcome.Painted);
        Assert.Equal((new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), calendar.Asked);
        Assert.Equal(["Piano recital"], subjects.Titles);
        Assert.Contains("a piano recital, Christmas", painter.Prompt);
        Assert.DoesNotContain("Piano recital", painter.Prompt);
        Assert.Equal(["2026-12"], backup.Kept);
        Assert.Equal([MonthPictureLog.Painted(2)], lines);

        using var kept = SKBitmap.Decode(Path.Combine(folder, MonthPictureSchedule.FileName(Today)));
        Assert.Equal(MonthPictureShelf.Width, kept.Width);
        Assert.Equal(600, kept.Height);
    }

    [Fact]
    public async Task ADriveCopyIsRestoredRatherThanPaintedAgain()
    {
        var folder = Folder();
        var painter = new FakePainter(Png());
        var lines = new List<string>();

        var outcome = await new MonthPictureRun(new FakeCalendar(), new FakeSubjects(), painter, new MonthPictureShelf(folder), new FakeBackup(Png()), lines.Add)
            .RunAsync(Today, CancellationToken.None);

        Assert.True(outcome.Painted);
        Assert.Null(painter.Prompt);
        Assert.True(File.Exists(Path.Combine(folder, MonthPictureSchedule.FileName(Today))));
        Assert.Equal([MonthPictureLog.Restored], lines);
    }

    [Fact]
    public async Task ARefusalPaintsNothingAndSaysWhy()
    {
        var folder = Folder();
        var lines = new List<string>();

        var outcome = await new MonthPictureRun(new FakeCalendar(Recital()), new FakeSubjects("snow"), new FakePainter(null, "Gemini refused the key"), new MonthPictureShelf(folder), new FakeBackup(), lines.Add)
            .RunAsync(Today, CancellationToken.None);

        Assert.False(outcome.Painted);
        Assert.Equal("Gemini refused the key", outcome.Why);
        Assert.Empty(Directory.GetFiles(folder));
        Assert.Equal([MonthPictureLog.NotPainted("Gemini refused the key")], lines);
    }

    [Fact]
    public async Task ACalendarThatWillNotReadPaintsNothingYet()
    {
        var painter = new FakePainter(Png());

        var outcome = await new MonthPictureRun(new FakeCalendar { Fails = true }, new FakeSubjects(), painter, new MonthPictureShelf(Folder()), new FakeBackup(), _ => { })
            .RunAsync(Today, CancellationToken.None);

        Assert.False(outcome.Painted);
        Assert.Equal("the calendar didn’t read", outcome.Why);
        Assert.Null(painter.Prompt);
    }

    [Fact]
    public async Task ABackupThatFailsStillKeepsThePictureOnThePhone()
    {
        var folder = Folder();
        var lines = new List<string>();

        var outcome = await new MonthPictureRun(new FakeCalendar(), new FakeSubjects(), new FakePainter(Png()), new MonthPictureShelf(folder), new FakeBackup { KeepFails = true }, lines.Add)
            .RunAsync(Today, CancellationToken.None);

        Assert.True(outcome.Painted);
        Assert.Contains(MonthPictureLog.Painted(0), lines);
        Assert.Contains("MONTH PICTURE not backed up: HttpRequestException", lines);
    }

    [Fact]
    public async Task APictureThatWillNotDecodeIsNotKept()
    {
        var folder = Folder();

        var outcome = await new MonthPictureRun(new FakeCalendar(), new FakeSubjects(), new FakePainter([1, 2, 3]), new MonthPictureShelf(folder), new FakeBackup(), _ => { })
            .RunAsync(Today, CancellationToken.None);

        Assert.False(outcome.Painted);
        Assert.Equal("the picture didn’t open", outcome.Why);
        Assert.Empty(Directory.GetFiles(folder));
    }

    [Fact]
    public void TheShelfOnlyOffersThisMonthsPicture()
    {
        var folder = Folder();
        File.WriteAllBytes(Path.Combine(folder, MonthPictureSchedule.FileName(new DateOnly(2026, 11, 2))), [1]);
        var shelf = new MonthPictureShelf(folder);

        Assert.Null(shelf.PathFor(Today));
        File.WriteAllBytes(Path.Combine(folder, MonthPictureSchedule.FileName(Today)), [1]);
        Assert.Equal(Path.Combine(folder, "month-2026-12.webp"), shelf.PathFor(Today));
    }
}
