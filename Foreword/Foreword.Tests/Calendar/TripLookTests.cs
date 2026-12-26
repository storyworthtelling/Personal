using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Install;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>Whose trips a look finds, and what it does about a calendar that would not open.</summary>
public class TripLookTests
{
    private static readonly DateOnly Today = new(2026, 1, 1);

    private static CalendarEvent Trip(string title, string calendar) => new()
    {
        Title = title,
        SourceCalendarId = calendar,
        IsAllDay = true,
        Start = Today.AddDays(1).ToDateTime(TimeOnly.MinValue),
        End = Today.AddDays(4).ToDateTime(TimeOnly.MinValue),
    };

    private static TripLook Look(CalendarRead read)
    {
        var calendar = new Mock<IGoogleCalendarClient>();
        calendar.Setup(c => c.GetEventsInRange(Today, Today.AddDays(TripLook.DaysAhead))).ReturnsAsync(read);
        return new TripLook(calendar.Object, new CalendarColumnMapper(
            Options.Create(new CalendarMappingOptions
            {
                Columns = [.. Household.Layout.People.Select(p => new ColumnChoice { Name = p.Name, HasAccount = Household.Layout.HasAccount(p) })],
                CalendarColumns = new() { ["alex-cal"] = Household.Alex, ["sam-cal"] = Household.Sam, ["skipped"] = Household.Alex },
                EveryoneCalendars = ["family"],
                NotPrintedCalendars = ["skipped"],
            }),
            Options.Create(new InstallOptions())));
    }

    [Fact]
    public async Task OnlyTheOwnersOwnTripsOnCalendarsTheyPlacedAreFound()
    {
        var look = Look(new CalendarRead(
            [Trip("Lake trip", "alex-cal"), Trip("Work conference", "sam-cal"), Trip("Family vacation", "family"), Trip("Cruise", "skipped"), Trip("Camping", "nobody-placed")], []));

        var away = await look.LookAsync(AwayPause.None, Today);

        Assert.Equal(["Family vacation", "Lake trip"], away.Trips.Select(trip => trip.Title).Order());
    }

    [Fact]
    public async Task ACalendarThatWouldNotOpenKeepsWhatWasFoundBefore()
    {
        var before = new AwayPause { Trips = [AwayTrip.Of("Lake trip", Today.AddDays(1), Today.AddDays(3), false), AwayTrip.Of("Old trip", Today.AddDays(-9), Today.AddDays(-7), false)] };

        var kept = await Look(new CalendarRead([], [new UnreadableCalendar("Alex", "refused")])).LookAsync(before, Today);
        var gone = await Look(CalendarRead.Nothing).LookAsync(before, Today);

        Assert.Equal("Lake trip", Assert.Single(kept.Trips).Title);
        Assert.Empty(gone.Trips);
    }
}
