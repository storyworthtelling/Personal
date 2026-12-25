using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Weather;
using Foreword.Infrastructure.Calendar;
using Foreword.Tests.Calendar;
using Xunit;

namespace Foreword.Tests.Clashes;

/// <summary>The week's conflict check: seven days read, each drive measured once a run, a day that won't read counted, not fatal.</summary>
public class ConflictCheckTests
{
    private static readonly DateOnly Today = new(2026, 12, 21);

    private static CalendarEvent At(DateOnly day, PersonColumn[] who, int h1, int h2, string title, string? location = null) => new()
    {
        Title = title,
        Location = location,
        Columns = who,
        Start = day.ToDateTime(new TimeOnly(h1, 0)),
        End = day.ToDateTime(new TimeOnly(h2, 0)),
    };

    private sealed class Routes(int minutes) : IRouteClient
    {
        public List<(string From, string To)> Asked { get; } = [];

        public Task<TravelLegs> Measure(IReadOnlyList<(string From, string To)> legs, DateTime departAfter)
        {
            Asked.AddRange(legs);
            return Task.FromResult(new TravelLegs([.. legs.Select(leg => (leg.From, leg.To, minutes))]));
        }
    }

    private static ConflictCheck Check(Func<DateOnly, IReadOnlyList<CalendarEvent>> week, IRouteClient routes) =>
        new(day => day == Today.AddDays(3) ? throw new HttpRequestException("calendar down") : Task.FromResult(week(day)),
            routes, Household.Alex, [Household.Alex, Household.Sam], [Household.Riley, Household.Jo]);

    [Fact]
    public async Task TheWeekIsReadAndItsConflictsGathered()
    {
        var routes = new Routes(25);
        var run = await Check(day => day == Today.AddDays(1)
            ? [At(day, [Household.Alex], 15, 16, "Dentist"), At(day, [Household.Alex], 15, 16, "Recital")]
            : [], routes).RunAsync(Today);

        Assert.Equal(ConflictKind.Overlap, Assert.Single(run.Found).Kind);
        Assert.Equal(6, run.DaysRead);
        Assert.Equal(1, run.DaysUnread);
    }

    [Fact]
    public async Task ADriveIsMeasuredOnceInTheRun()
    {
        var routes = new Routes(25);

        await Check(day => [At(day, [Household.Sam], 17, 18, "Soccer", "Veterans Park")], routes).RunAsync(Today);

        Assert.Equal([("Home", "Veterans Park")], routes.Asked);
    }

    [Fact]
    public async Task ADriveThatCantBeMadeIsFound()
    {
        var run = await Check(day => day == Today
            ? [At(day, [Household.Sam], 16, 18, "Vet", "Maple Vets"), At(day, [Household.Sam], 18, 19, "Soccer", "Veterans Park")]
            : [], new Routes(25)).RunAsync(Today);

        Assert.Equal(ConflictKind.Drive, Assert.Single(run.Found).Kind);
    }

    [Fact]
    public void TheLogLineIsCountsOnly()
    {
        var run = new ConflictRun(
            [new Conflict(ConflictKind.Pickup, Today, Today.ToDateTime(TimeOnly.MinValue), "k", "Nobody picks Riley up", "Swim ends …")], 7, 0);

        Assert.Equal("CONFLICTS 1 found (overlap 0, pickup 1, drive 0); 7 days read, 0 unread", run.LogLine());
    }
}
