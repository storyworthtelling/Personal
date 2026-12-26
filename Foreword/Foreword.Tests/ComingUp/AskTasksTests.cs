using Foreword.Domain.ComingUp;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.ComingUp;
using Xunit;

namespace Foreword.Tests.ComingUp;

/// <summary>Slips to sign and things to bring, on the tasks a week ahead (the owner's approved board 6). Invented throughout.</summary>
public class AskTasksTests
{
    private static readonly DateOnly Sat27 = new(2025, 12, 27);
    private static readonly DateOnly Trip = new(2026, 1, 9);
    private static readonly DateOnly Due = new(2026, 1, 2);

    private static readonly PostAsk Slip = new("a1", "trip", "Museum trip", Trip, "Sign the museum trip slip", Due, "school");
    private static readonly PostAsk Shirt = new("a2", "concert", "Winter concert", new DateOnly(2025, 12, 30), "Find a white shirt for the concert", null, "flyer");

    private static CalendarEvent Event(string id, DateOnly on) => new() { EventId = id, Title = "Any", Start = on.ToDateTime(new TimeOnly(9, 0)), End = on.ToDateTime(new TimeOnly(10, 0)) };

    private static AskPlan Plan(ComingUpBook book, DateOnly today, IReadOnlyList<PostAsk> asks, IReadOnlyList<CalendarEvent> events, IReadOnlyList<ForewordTask>? own = null, bool readAll = true) =>
        AskTasks.Plan(book, asks, events, own ?? [], today, AskTasks.LookTo(book, asks, today), readAll);

    [Fact]
    public void ASlipIsAskedForAWeekBeforeItIsDueNotBeforeTheTrip()
    {
        Assert.Empty(Plan(ComingUpBook.Empty, Due.AddDays(-8), [Slip], [Event("trip", Trip)]).Tasks);

        var task = Assert.Single(Plan(ComingUpBook.Empty, Due.AddDays(-7), [Slip], [Event("trip", Trip)]).Tasks);

        Assert.Equal("Sign the museum trip slip", task.Title);
        Assert.Equal("Due Fri 2 Jan · from school mail", task.About);
        Assert.Equal(TaskKind.Once, task.Kind);
        Assert.Null(task.Due); // it prints from the first morning, so it can be done early
        Assert.False(TaskAway.NeedsHome(task)); // a trip away doesn't move the day it is due
    }

    [Fact]
    public void AThingToBringSaysWhatItIsFor()
    {
        var task = Assert.Single(Plan(ComingUpBook.Empty, Sat27, [Shirt], [Event("concert", Shirt.On)]).Tasks);

        Assert.Equal("Winter concert Tue 30 Dec · from a flyer", task.About);
    }

    [Fact]
    public void OrdinaryMailIsNotCalledSchoolMail() =>
        Assert.EndsWith("· from mail", Assert.Single(Plan(ComingUpBook.Empty, Sat27, [Shirt with { From = "mail" }], [Event("concert", Shirt.On)]).Tasks).About);

    [Fact]
    public void ASlipAlreadyLateIsStillAskedForWhileTheTripIsAhead() =>
        Assert.Single(Plan(ComingUpBook.Empty, Due.AddDays(2), [Slip], [Event("trip", Trip)]).Tasks);

    [Fact]
    public void OneDeletedOrDoneIsNeverMadeAgain()
    {
        var first = Plan(ComingUpBook.Empty, Sat27, [Shirt], [Event("concert", Shirt.On)]);

        var next = Plan(first.Book, Sat27.AddDays(1), [Shirt], [Event("concert", Shirt.On)], own: []);

        Assert.Empty(next.Tasks);
        Assert.Empty(next.Gone);
    }

    [Fact]
    public void ItFollowsAnEventThatMovesAndIsQuietWhenNothingDid()
    {
        var first = Plan(ComingUpBook.Empty, Sat27, [Shirt], [Event("concert", Shirt.On)]);

        Assert.Empty(Plan(first.Book, Sat27, [Shirt], [Event("concert", Shirt.On)], first.Tasks).Tasks);
        var moved = Assert.Single(Plan(first.Book, Sat27, [Shirt], [Event("concert", Shirt.On.AddDays(2))], first.Tasks).Tasks);
        Assert.Equal(first.Tasks[0].Id, moved.Id);
        Assert.Equal("Winter concert Thu 1 Jan · from a flyer", moved.About);
    }

    [Fact]
    public void ACalledOffEventTakesItsTaskAwayOnlyWhenEveryCalendarOpened()
    {
        var first = Plan(ComingUpBook.Empty, Sat27, [Shirt], [Event("concert", Shirt.On)]);

        Assert.Empty(Plan(first.Book, Sat27, [Shirt], [], first.Tasks, readAll: false).Gone);
        var gone = Plan(first.Book, Sat27, [Shirt], [], first.Tasks);
        Assert.Equal(first.Tasks[0].Id, Assert.Single(gone.Gone));

        // Back on the calendar, it asks again.
        Assert.Single(Plan(gone.Book, Sat27, [Shirt], [Event("concert", Shirt.On)]).Tasks);
    }

    [Fact]
    public void ADoneOneIsLeftWhenItsEventGoes()
    {
        var first = Plan(ComingUpBook.Empty, Sat27, [Shirt], [Event("concert", Shirt.On)]);

        Assert.Empty(Plan(first.Book, Sat27, [Shirt], [], [first.Tasks[0] with { DoneOn = Sat27 }]).Gone);
    }

    [Fact]
    public void AnEventNeverSeenAsksNothingUnlessACalendarWouldNotOpen()
    {
        Assert.Empty(Plan(ComingUpBook.Empty, Sat27, [Shirt], []).Tasks);
        Assert.Single(Plan(ComingUpBook.Empty, Sat27, [Shirt], [], readAll: false).Tasks);
    }

    [Fact]
    public void OneAskOnTwoCalendarsIsOneTask()
    {
        var plan = Plan(ComingUpBook.Empty, Sat27, [Shirt, Shirt with { Event = "other" }], [Event("concert", Shirt.On), Event("other", Shirt.On)]);

        Assert.Single(plan.Tasks);

        // One copy deleted: the other still stands.
        Assert.Empty(Plan(plan.Book, Sat27, [Shirt, Shirt with { Event = "other" }], [Event("other", Shirt.On)], plan.Tasks).Gone);
    }

    [Fact]
    public void OneDayOfASeriesIsFoundUnderTheSeries()
    {
        // Post may have matched one day of a series, whose id is the series' and the day.
        var plan = Plan(ComingUpBook.Empty, Sat27, [Shirt with { Event = "concert_20251230T150000Z" }], [Event("concert", Shirt.On.AddDays(7)), Event("concert", Shirt.On)]);

        Assert.Equal("Winter concert Tue 30 Dec · from a flyer", Assert.Single(plan.Tasks).About);
    }

    [Fact]
    public void TheLookGoesAsFarAsTheEventsThatAskButNoFurtherThanTwoMonths()
    {
        Assert.Equal(Sat27.AddDays(Occasions.DaysAhead), AskTasks.LookTo(ComingUpBook.Empty, [], Sat27));
        Assert.Equal(Sat27.AddDays(30), AskTasks.LookTo(ComingUpBook.Empty, [Slip with { On = Sat27.AddDays(30) }], Sat27));
        Assert.Equal(Sat27.AddDays(AskTasks.MostDays), AskTasks.LookTo(ComingUpBook.Empty, [Slip with { On = Sat27.AddDays(300) }], Sat27));
    }

    [Fact]
    public void AnEventPastTheLookIsTakenAtPostsWord()
    {
        var far = Slip with { On = Sat27.AddDays(200) };

        var first = Plan(ComingUpBook.Empty, Sat27, [far], []);
        Assert.Single(first.Tasks);
        Assert.Empty(Plan(first.Book, Sat27, [far], [], first.Tasks).Gone);
    }

    [Fact]
    public void PostsListIsReadAndADoubtfulLineIsDropped()
    {
        const string json = """
            [{"id":"a1","event":"trip","title":"Museum trip","on":"2026-01-09","do":"Sign the museum trip slip","by":"2026-01-02","from":"school"},
             {"id":"a2","event":"concert","title":"Winter concert","on":"2025-12-30","do":"Find a white shirt for the concert","from":"flyer"},
             {"id":"a3","event":"x","title":"No day","do":"Sign it","from":"mail"},{"id":"","event":"x","title":"t","on":"2026-01-09","do":"d","from":"mail"},7]
            """;

        Assert.Equal([Slip, Shirt], PostAsks.Read(json));
        Assert.Null(PostAsks.Read("{nope"));
        Assert.Null(PostAsks.Read(null));
    }

    [Fact]
    public void TheListIsKeptOnThePhoneAndALostFileAsksNothing()
    {
        var path = Path.Combine(Path.GetTempPath(), "asks-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            Assert.Empty(new PostAsksFile(path).Asks());
            new PostAsksFile(path).Replace([Slip, Shirt]);
            Assert.Equal([Slip, Shirt], new PostAsksFile(path).Asks());
            new PostAsksFile(path).Replace([]);
            Assert.Empty(new PostAsksFile(path).Asks());
        }
        finally
        {
            File.Delete(path);
        }
    }
}
