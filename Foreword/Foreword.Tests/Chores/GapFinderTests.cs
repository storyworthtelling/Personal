using Foreword.Domain.Chores;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.Chores;

public class GapFinderTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DayWindow Window = new(new TimeOnly(7, 0), new TimeOnly(20, 0));

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    private static TimeBlock Busy(int fromHour, int fromMinute, int toHour, int toMinute) =>
        new(At(fromHour, fromMinute), At(toHour, toMinute));

    [Fact]
    public void AnEmptyDayIsOneGapTheWholeWindow()
    {
        var gaps = GapFinder.Find(Monday, Window, [], GapFinder.MinimumGap);

        var gap = Assert.Single(gaps);
        Assert.Equal(At(7), gap.Start);
        Assert.Equal(At(20), gap.End);
    }

    [Fact]
    public void AMeetingSplitsTheDayInTwo()
    {
        var gaps = GapFinder.Find(Monday, Window, [Busy(9, 0, 17, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(7), At(9)), new TimeBlock(At(17), At(20))], gaps);
    }

    [Fact]
    public void OverlappingAndAdjacentBusyTimesAreOneStretch()
    {
        var gaps = GapFinder.Find(Monday, Window, [Busy(9, 0, 10, 30), Busy(10, 0, 12, 0), Busy(12, 0, 13, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(7), At(9)), new TimeBlock(At(13), At(20))], gaps);
    }

    [Fact]
    public void AGapUnderTheMinimumIsDropped()
    {
        // 7:00–8:50 stays, 9:05–9:15 is ten minutes and goes.
        var gaps = GapFinder.Find(Monday, Window, [Busy(8, 50, 9, 5), Busy(9, 15, 20, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(7), At(8, 50))], gaps);
    }

    [Fact]
    public void AGapOfExactlyTheMinimumIsKept()
    {
        var gaps = GapFinder.Find(Monday, Window, [Busy(7, 15, 20, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(7), At(7, 15))], gaps);
        Assert.Equal(TimeSpan.FromMinutes(15), GapFinder.MinimumGap);
    }

    [Fact]
    public void BusyTimeOutsideTheWindowIsIgnoredAndOneOverTheEdgeIsClipped()
    {
        var gaps = GapFinder.Find(Monday, Window, [Busy(5, 0, 6, 0), Busy(6, 30, 8, 0), Busy(19, 0, 22, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(8), At(19))], gaps);
    }

    [Fact]
    public void ProtectedWindowsAreBusyLikeAnyMeeting()
    {
        var dinner = ProtectedWindows.Dinner(Monday, new TimeOnly(17, 30), TimeSpan.FromMinutes(60));

        var gaps = GapFinder.Find(Monday, Window, [.. dinner, Busy(9, 0, 17, 0)], GapFinder.MinimumGap);

        Assert.Equal([new TimeBlock(At(7), At(9)), new TimeBlock(At(17), At(17, 30)), new TimeBlock(At(18, 30), At(20))], gaps);
    }

    [Fact]
    public void ADinnerThatRunsPastMidnightStopsAtTheEndOfTheDay()
    {
        var dinner = ProtectedWindows.Dinner(Monday, new TimeOnly(23, 30), TimeSpan.FromMinutes(120));

        Assert.Equal(new TimeBlock(At(23, 30), Monday.AddDays(1).ToDateTime(TimeOnly.MinValue)), Assert.Single(dinner));
    }

    [Fact]
    public void TheWindowEndsAtBedtimeAndStartsAtTheDefault()
    {
        var window = DayWindow.For(new TimeOnly(19, 30));

        Assert.Equal(new TimeOnly(7, 0), window.Start);
        Assert.Equal(new TimeOnly(19, 30), window.End);
    }

    [Fact]
    public void WithNoBedtimeTheWindowEndsAtTheDefault()
    {
        Assert.Equal(DayWindow.DefaultEnd, DayWindow.For(null).End);
    }

    [Fact]
    public void ATimedEventAndAWorkBlockAreBusyButAllDayAndOffDaysAreNot()
    {
        var events = new[]
        {
            new CalendarEvent { Title = "Dentist", Start = At(8), End = At(9) },
            new CalendarEvent { Title = "Work", Start = At(10), End = At(16), Kind = EventKind.WorkBlock },
            new CalendarEvent { Title = "Birthday", Start = At(0), End = At(0).AddDays(1), IsAllDay = true },
            new CalendarEvent { Title = "Day off", Start = At(0), End = At(0).AddDays(1), Kind = EventKind.OffDay },
            new CalendarEvent { Title = "Yesterday", Start = At(8).AddDays(-1), End = At(9).AddDays(-1) },
        };

        var busy = BusyTimes.From(events, Monday);

        Assert.Equal([new TimeBlock(At(8), At(9)), new TimeBlock(At(10), At(16))], busy);
    }

    [Fact]
    public void AnEventThatStartedYesterdayIsClippedToToday()
    {
        var overnight = new CalendarEvent { Title = "Sleepover", Start = At(21).AddDays(-1), End = At(9) };

        Assert.Equal([new TimeBlock(At(0), At(9))], BusyTimes.From([overnight], Monday));
    }
}
