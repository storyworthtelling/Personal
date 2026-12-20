using Foreword.Domain.Calendar;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>The month on Today's wall calendar (Phase 2 design, the approved mock-up B).</summary>
public class WallCalendarTests
{
    private static readonly DateOnly Today = new(2026, 12, 20);

    [Fact]
    public void TheMonthStartsUnderItsWeekdayOnASundayFirstSheet()
    {
        // 1 December 2026 is a Tuesday, so two blank squares lead.
        var sheet = MonthSheet.For(Today, new HashSet<int>());

        Assert.Equal("December", sheet.MonthName);
        Assert.Equal(["S", "M", "T", "W", "T", "F", "S"], MonthSheet.Weekdays);
        Assert.Null(sheet.Cells[0]);
        Assert.Null(sheet.Cells[1]);
        Assert.Equal(1, sheet.Cells[2]!.Day);
        Assert.Equal(33, sheet.Cells.Count);
    }

    [Fact]
    public void DaysGoneAreStruckTodayIsRingedAndTheRestAreAhead()
    {
        var sheet = MonthSheet.For(Today, new HashSet<int>());
        var days = sheet.Cells.OfType<MonthDay>().ToList();

        Assert.All(days.Where(d => d.Day < 20), d => Assert.True(d.Gone));
        Assert.True(days.Single(d => d.Day == 20).IsToday);
        Assert.False(days.Single(d => d.Day == 20).Gone);
        Assert.All(days.Where(d => d.Day > 20), d => Assert.False(d.Gone || d.IsToday));
    }

    [Fact]
    public void ADayWithSomethingOnTheCalendarCarriesADot()
    {
        var sheet = MonthSheet.For(Today, new HashSet<int> { 3, 24 });
        var days = sheet.Cells.OfType<MonthDay>().ToList();

        Assert.True(days.Single(d => d.Day == 3).Busy);
        Assert.True(days.Single(d => d.Day == 24).Busy);
        Assert.False(days.Single(d => d.Day == 20).Busy);
    }

    [Fact]
    public void TheSheetSaysItselfInOneSentence()
    {
        var sheet = MonthSheet.For(Today, new HashSet<int> { 3, 24 });

        Assert.Equal("December. Today is Sunday the 20th. 2 days have something on the calendar.", sheet.Description);
        Assert.Equal("December. Today is Sunday the 20th.", MonthSheet.For(Today, new HashSet<int>()).Description);
    }

    [Theory]
    [InlineData(12, Season.Winter)]
    [InlineData(1, Season.Winter)]
    [InlineData(2, Season.Winter)]
    [InlineData(3, Season.Spring)]
    [InlineData(5, Season.Spring)]
    [InlineData(6, Season.Summer)]
    [InlineData(8, Season.Summer)]
    [InlineData(9, Season.Autumn)]
    [InlineData(11, Season.Autumn)]
    public void EachMonthHasItsSeason(int month, Season season) =>
        Assert.Equal(season, Seasons.Of(month));

    [Fact]
    public void EachSeasonNamesItsPaintedPicture()
    {
        Assert.Equal("calendar/winter.webp", Seasons.Picture(Season.Winter));
        Assert.Equal("calendar/autumn.webp", Seasons.Picture(Season.Autumn));
    }

    [Fact]
    public void BusyDaysAreEveryDayOfThisMonthAnEventTouches()
    {
        var events = new[]
        {
            Timed(new DateTime(2026, 12, 3, 15, 0, 0), new DateTime(2026, 12, 3, 16, 0, 0)),
            // An all-day event's end is the day after, exclusive.
            AllDay(new DateOnly(2026, 12, 24), new DateOnly(2026, 12, 26)),
            // Overnight: touches both days.
            Timed(new DateTime(2026, 12, 10, 22, 0, 0), new DateTime(2026, 12, 11, 1, 0, 0)),
            // Ends at midnight: the next day is untouched.
            Timed(new DateTime(2026, 12, 14, 20, 0, 0), new DateTime(2026, 12, 15, 0, 0, 0)),
            // Runs in from November and out into January.
            AllDay(new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 2)),
            AllDay(new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 3)),
        };

        Assert.Equal(
            [1, 3, 10, 11, 14, 24, 25, 31],
            BusyDays.In(Today, events).Order().ToArray());
    }

    [Fact]
    public void ForewordsOwnTaskTimeBlocksAreNotSomethingOnTheCalendar()
    {
        var block = new CalendarEvent
        {
            Title = "Task time",
            Start = new DateTime(2026, 12, 5, 9, 0, 0),
            End = new DateTime(2026, 12, 5, 10, 0, 0),
            TaskTimeKey = "fw-task-time:x",
        };

        Assert.Empty(BusyDays.In(Today, [block]));
    }

    private static CalendarEvent Timed(DateTime start, DateTime end) => new() { Title = "Invented", Start = start, End = end };

    private static CalendarEvent AllDay(DateOnly start, DateOnly endExclusive) => new()
    {
        Title = "Invented",
        Start = start.ToDateTime(TimeOnly.MinValue),
        End = endExclusive.ToDateTime(TimeOnly.MinValue),
        IsAllDay = true,
    };

    [Fact]
    public void TheDaysAreKeptForTheirOwnMonthOnly()
    {
        var kept = BusyDays.Encode(Today, new HashSet<int> { 24, 3 });

        Assert.Equal("2026-12:3,24", kept);
        Assert.Equal([3, 24], BusyDays.Decode(Today, kept).Order().ToArray());
        Assert.Empty(BusyDays.Decode(new DateOnly(2027, 1, 2), kept));
        Assert.Empty(BusyDays.Decode(Today, null));
        Assert.Equal([5], BusyDays.Decode(Today, "2026-12:5,x,40").ToArray());
    }
}
