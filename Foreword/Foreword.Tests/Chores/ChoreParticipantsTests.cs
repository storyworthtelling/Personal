using Foreword.Domain.Models;
using Foreword.Infrastructure.Chores;
using Storyworthtelling.People;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreParticipantsTests
{
    private static readonly DateTime Start = new(2026, 12, 14, 9, 0, 0);

    private static HouseholdPerson Adult(string id, string name, string? address = "x@example.com", string? calendar = null) =>
        new(id, name, false, null, false, address, calendar);

    private static HouseholdPerson Child(string id, string name) => new(id, name, true, null, false, null, null);

    private static CalendarEvent Event(string title, params string[] columns) => new()
    {
        Title = title,
        Start = Start,
        End = Start.AddHours(1),
        Columns = [.. columns.Select(name => new PersonColumn(name))],
    };

    private static HouseholdPeople Household(params HouseholdPerson[] people) => new(people, HouseholdRhythm.None, []);

    [Fact]
    public void OnlyAdultsAreGivenChores()
    {
        var found = ChoreParticipants.From(Household(Adult("sam", "Sam"), Child("kit", "Kit")), []);

        Assert.Equal(["sam"], found.Select(p => p.PersonId));
    }

    [Fact]
    public void AnAdultsBlocksGoOnTheirOwnCalendarElseTheirAddress()
    {
        var found = ChoreParticipants.From(Household(Adult("sam", "Sam", "sam@example.com", "sam-cal"), Adult("lee", "Lee", "lee@example.com")), []);

        Assert.Equal(["sam-cal", "lee@example.com"], found.Select(p => p.CalendarId));
    }

    [Fact]
    public void AnAdultWithNowhereToWriteIsLeftOut()
    {
        var found = ChoreParticipants.From(Household(Adult("sam", "Sam", address: null)), []);

        Assert.Empty(found);
    }

    [Fact]
    public void EachPersonGetsTheEventsInTheirColumnIncludingSharedOnes()
    {
        var events = new[] { Event("Dentist", "Sam"), Event("Swim", "Sam", "Lee"), Event("Book club", "Lee"), Event("Unrouted") };

        var found = ChoreParticipants.From(Household(Adult("sam", "Sam"), Adult("lee", "Lee")), events);

        Assert.Equal(["Dentist", "Swim"], found[0].Events.Select(e => e.Title));
        Assert.Equal(["Swim", "Book club"], found[1].Events.Select(e => e.Title));
    }

    [Fact]
    public void TheRhythmCarriesDinnerAndBedtime()
    {
        var rhythm = ChoreRhythm.From(new HouseholdRhythm { DinnerStart = new TimeOnly(18, 0), DinnerLength = TimeSpan.FromMinutes(45), Bedtime = new TimeOnly(19, 30) });

        Assert.Equal(new ChoreRhythm(new TimeOnly(18, 0), TimeSpan.FromMinutes(45), new TimeOnly(19, 30)), rhythm);
    }
}
