using Foreword.Domain.Calendar;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>
/// Painting each month's picture on the phone (owner's ruling, Dec 2026): from the month's events,
/// activities, holidays and the turn of the season, never a name, place or time.
/// </summary>
public class MonthPictureTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    private static CalendarEvent At(int day, string title, string? taskTime = null) => new()
    {
        Title = title,
        Start = new DateTime(2026, 12, day, 15, 0, 0),
        End = new DateTime(2026, 12, day, 16, 0, 0),
        TaskTimeKey = taskTime,
    };

    [Fact]
    public void TheFactsAreTheMonthsEntriesOnceEachAndNotForewordsOwnBlocks()
    {
        var titles = MonthPictureFacts.Titles(Today, [
            At(3, "Piano recital"),
            At(10, " piano recital "),
            At(5, "Task time", "fw-task-time:x"),
            At(24, "Christmas Eve"),
            new CalendarEvent { Title = "Next month", Start = new DateTime(2027, 1, 4, 9, 0, 0), End = new DateTime(2027, 1, 4, 10, 0, 0) },
        ]);

        Assert.Equal(["Piano recital", "Christmas Eve"], titles);
    }

    [Fact]
    public void AtMostFortyEntriesGoAndEachIsCutShort()
    {
        var many = Enumerable.Range(1, 60).Select(n => At(1 + n % 28, "Entry " + n + new string('x', 200))).ToList();

        var titles = MonthPictureFacts.Titles(Today, many);

        Assert.Equal(MonthPictureFacts.MostEntries, titles.Count);
        Assert.All(titles, title => Assert.True(title.Length <= MonthPictureFacts.LongestEntry));
    }

    [Fact]
    public void TheSubjectsAreAFewPlainWordsWithNoDigits()
    {
        var subjects = MonthSubjects.Parse("""{"subjects":["a piano recital","Christmas","the first snow","a 5k run","a birthday cake with candles for someone","sledding","ice skating"]}""");

        Assert.Equal(["a piano recital", "Christmas", "the first snow", "sledding"], subjects);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"subjects":"snow"}""")]
    public void AReplyThatWillNotReadIsNoSubjects(string reply) =>
        Assert.Empty(MonthSubjects.Parse(reply));

    [Fact]
    public void TheSubjectsAreReadFromAJsonObjectInsideOtherWords() =>
        Assert.Equal(["snow"], MonthSubjects.Parse("Here you go:\n```json\n{\"subjects\":[\"snow\"]}\n```"));

    [Fact]
    public void TheRequestNamesTheMonthAndListsItsEntries()
    {
        var ask = MonthSubjects.Ask(Today, ["Piano recital", "Christmas Eve"]);

        Assert.Contains("December", ask);
        Assert.Contains("- Piano recital", ask);
        Assert.Contains("- Christmas Eve", ask);
    }

    [Fact]
    public void ThePromptIsTheApprovedLinocutWithTheSubjectsAndTheSeason()
    {
        var prompt = MonthPicturePrompt.For(Today, ["a piano recital", "Christmas"]);

        Assert.Contains("linocut", prompt);
        Assert.Contains("terracotta and deep ink grey", prompt);
        Assert.Contains("a piano recital, Christmas", prompt);
        Assert.Contains("winter", prompt);
        Assert.Contains("no text", prompt);
    }

    [Fact]
    public void AMonthWithNothingOnTheCalendarIsPaintedFromItsSeasonAlone()
    {
        var prompt = MonthPicturePrompt.For(new DateOnly(2026, 4, 2), []);

        Assert.Contains("spring", prompt);
        Assert.DoesNotContain("The subjects", prompt);
    }

    [Fact]
    public void AMonthWithoutItsPictureIsDueAndATryWaitsSixHoursBeforeTheNext()
    {
        var now = new DateTimeOffset(2026, 12, 20, 8, 0, 0, TimeSpan.Zero);

        Assert.True(MonthPictureSchedule.Due(Today, paintedMonth: "2026-11", lastTry: null, now));
        Assert.False(MonthPictureSchedule.Due(Today, paintedMonth: "2026-12", lastTry: null, now));
        Assert.False(MonthPictureSchedule.Due(Today, "2026-11", now.AddHours(-2), now));
        Assert.True(MonthPictureSchedule.Due(Today, "2026-11", now.AddHours(-6), now));
    }

    [Fact]
    public void EachMonthsPictureHasItsOwnFile()
    {
        Assert.Equal("2026-12", MonthPictureSchedule.Month(Today));
        Assert.Equal("month-2026-12.webp", MonthPictureSchedule.FileName(Today));
    }

    [Fact]
    public void TheLogLineIsTheOutcomeAndCountsOnly()
    {
        Assert.Equal("MONTH PICTURE painted from 3 subjects", MonthPictureLog.Painted(3));
        Assert.Equal("MONTH PICTURE painted from the season alone", MonthPictureLog.Painted(0));
        Assert.Equal("MONTH PICTURE restored from Drive", MonthPictureLog.Restored);
        Assert.Equal("MONTH PICTURE not painted: no Gemini key", MonthPictureLog.NotPainted("no Gemini key"));
    }
}
