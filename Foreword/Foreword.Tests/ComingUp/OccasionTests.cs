using Foreword.Domain.ComingUp;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.ComingUp;

/// <summary>Which birthdays, parties and school events are coming, and whose. Every name is invented.</summary>
public class OccasionTests
{
    private static readonly DateOnly Today = new(2025, 12, 27);
    private static readonly DateOnly Sat3 = new(2026, 1, 3);

    private static readonly OccasionHousehold Family = new(
    [
        new HouseholdBirthday("alex", "Alex", new DateOnly(1985, 6, 1), IsChild: false),
        new HouseholdBirthday("sam", "Sam", new DateOnly(1986, 1, 5), IsChild: false),
        new HouseholdBirthday("robin", "Robin", new DateOnly(2017, 1, 3), IsChild: true),
        new HouseholdBirthday("wren", "Wren", null, IsChild: true),
    ], "alex");

    private static CalendarEvent Event(string title, DateOnly day, TimeOnly? at = null, string calendar = "family", string id = "e1", bool declined = false,
        RecurrenceFrequency repeats = RecurrenceFrequency.None, params string[] who) => new()
    {
        Title = title,
        EventId = id,
        IsDeclined = declined,
        SourceCalendarId = calendar,
        IsAllDay = at is null,
        Start = day.ToDateTime(at ?? TimeOnly.MinValue),
        End = day.ToDateTime(at ?? TimeOnly.MinValue).AddHours(at is null ? 24 : 1),
        Recurrence = repeats,
        Columns = [.. who.Select(name => new PersonColumn(name))],
    };

    private static OccasionCalendar Calendar(params CalendarEvent[] events) => new(events, id => id is "family" or "robin-cal", _ => true);

    [Fact]
    public void AHouseholdBirthdaySaysTheAgeAndOneWithNoBirthdateIsNotSaid()
    {
        var found = Occasions.Birthdays(Family, [], Today);

        var robin = Assert.Single(found, o => o.Person == "Robin");
        Assert.Equal("Robin turns 9", robin.Title);
        Assert.Equal(Sat3, robin.On);
        Assert.True(robin.Household);
        Assert.DoesNotContain(found, o => o.Person == "Wren");
    }

    [Fact]
    public void AContactsBirthdayNamesThemAndNeverAnAge()
    {
        var found = Occasions.Birthdays(Family, [new ContactBirthday("Jordan Sample", 1, 3, Starred: true)], Today);

        Assert.Equal("Jordan Sample’s birthday", Assert.Single(found, o => o.Person == "Jordan Sample").Title);
    }

    [Fact]
    public void AContactWhoIsInTheHouseholdIsSaidOnce()
    {
        var found = Occasions.Birthdays(Family, [new ContactBirthday("Robin Sample", 1, 3, Starred: true)], Today);

        Assert.Single(found, o => o.On == Sat3);
    }

    [Fact]
    public void WhoGetsTheGiftFollowsTheRulings()
    {
        var found = Occasions.Birthdays(Family,
            [new ContactBirthday("Jordan Sample", 1, 3, Starred: true), new ContactBirthday("Casey Sample", 1, 4, Starred: false)], Today);

        Assert.Equal(GiftFor.Household, found.Single(o => o.Person == "Robin").Gift);
        Assert.Equal(GiftFor.Own, found.Single(o => o.Person == "Sam").Gift); // the other adult: never on a list they can see
        Assert.Equal(GiftFor.HouseholdMine, found.Single(o => o.Person == "Jordan Sample").Gift);
        Assert.Equal(GiftFor.Nobody, found.Single(o => o.Person == "Casey Sample").Gift);
    }

    [Fact]
    public void YourOwnBirthdayAsksYouForNothing()
    {
        var found = Occasions.Birthdays(Family with { Me = "sam" }, [], Today);

        Assert.Equal(GiftFor.Nobody, found.Single(o => o.Person == "Sam").Gift);
    }

    [Fact]
    public void WithOneAdultEveryGiftIsTheirOwn()
    {
        var alone = new OccasionHousehold([.. Family.People.Where(p => p.Id != "sam")], "alex");

        var found = Occasions.Birthdays(alone, [new ContactBirthday("Jordan Sample", 1, 3, Starred: true)], Today);

        Assert.All(found, o => Assert.Equal(GiftFor.Own, o.Gift));
    }

    [Fact]
    public void ALeapDayBirthdayIsKeptOnTheLastOfFebruary()
    {
        var found = Occasions.Birthdays(Family, [new ContactBirthday("Lee Sample", 2, 29, Starred: false)], new DateOnly(2026, 2, 20));

        Assert.Equal(new DateOnly(2026, 2, 28), Assert.Single(found).On);
    }

    [Fact]
    public void ASchoolEventOnTheFamilyCalendarSaysItsTimeAndTheChild()
    {
        var found = Occasions.Events(Calendar(Event("Winter concert", Today.AddDays(3), new TimeOnly(18, 30), who: "Robin")), Family, _ => null, Today);

        var concert = Assert.Single(found);
        Assert.Equal(OccasionKind.School, concert.Kind);
        Assert.Equal("Winter concert, 6:30 pm · Robin", concert.Title);
        Assert.Equal(GiftFor.Nobody, concert.Gift);
    }

    [Fact]
    public void AnEventForTheWholeFamilyNamesNobody()
    {
        var found = Occasions.Events(Calendar(Event("Science fair", Sat3, new TimeOnly(10, 0), who: ["Alex", "Sam", "Robin", "Wren"])), Family, _ => null, Today);

        Assert.Equal("Science fair, 10:00 am", Assert.Single(found).Title);
    }

    [Fact]
    public void ARepeatingEventOrOneOnSomebodysOwnCalendarIsNotASchoolEvent()
    {
        var found = Occasions.Events(Calendar(
            Event("School choir", Sat3, new TimeOnly(15, 0), id: "a", repeats: RecurrenceFrequency.Weekly),
            Event("School board call", Sat3, new TimeOnly(9, 0), "alex-cal", "b")), Family, _ => null, Today);

        Assert.Empty(found);
    }

    [Fact]
    public void AnEventTheWordsDontSettleIsWhatTheReadingSaid()
    {
        var calendar = Calendar(Event("Bridge build night", Sat3, new TimeOnly(18, 0), id: "a", who: "Robin"), Event("Dentist", Sat3, new TimeOnly(9, 0), id: "b", who: "Robin"));

        Assert.Equal(["Bridge build night", "Dentist"], Occasions.ToRead(calendar, _ => null, Today));
        Assert.Equal("Bridge build night, 6:00 pm · Robin", Assert.Single(Occasions.Events(calendar, Family, title => title == "Bridge build night", Today)).Title);
    }

    [Fact]
    public void APartyOnAnyCalendarCountsUnlessItWasDeclined()
    {
        var found = Occasions.Events(Calendar(
            Event("Jordan’s birthday party", Sat3, new TimeOnly(14, 0), "alex-cal", "a"),
            Event("Casey's Birthday Party", Sat3, new TimeOnly(16, 0), "family", "b", who: "Robin"),
            Event("Lee's birthday party", Sat3, new TimeOnly(17, 0), "alex-cal", "c", declined: true)), Family, _ => null, Today);

        Assert.Equal(["Jordan", "Casey"], found.Select(o => o.Person));
        Assert.Equal(GiftFor.HouseholdMine, found[0].Gift);
        Assert.Equal(GiftFor.Household, found[1].Gift);
        Assert.Equal("Casey's Birthday Party, 4:00 pm · Robin", found[1].Title);
    }

    [Fact]
    public void TheSamePartyOnTwoCalendarsIsOne()
    {
        var found = Occasions.Events(Calendar(
            Event("Jordan’s birthday party", Sat3, new TimeOnly(14, 0), "alex-cal", "a"),
            Event("Jordan’s birthday party", Sat3, new TimeOnly(14, 0), "robin-cal", "b", who: "Robin")), Family, _ => null, Today);

        Assert.Equal(GiftFor.Household, Assert.Single(found).Gift);
    }

    [Fact]
    public void APartyOnACalendarThatIsNotPrintedAsksForAGiftAndIsNotSaid()
    {
        var calendar = new OccasionCalendar([Event("Jordan’s birthday party", Sat3, new TimeOnly(14, 0), "quiet")], _ => false, id => id != "quiet");

        var party = Assert.Single(Occasions.Events(calendar, Family, _ => null, Today));

        Assert.False(party.Printed);
        Assert.Equal(GiftFor.HouseholdMine, party.Gift);
    }

    [Theory]
    [InlineData("Jordan’s birthday party", true, "Jordan")]
    [InlineData("Jordan Sample's 9th birthday party", true, "Jordan Sample")]
    [InlineData("Robin at Jordan's bday party", true, "Jordan")]
    [InlineData("Birthday party for Jordan", true, "Jordan")]
    [InlineData("Jordan turns 9!", true, "Jordan")]
    [InlineData("Jordan birthday party", true, "Jordan")]
    [InlineData("Birthday party", true, null)]
    [InlineData("birthday party at the pool", true, null)]
    [InlineData("Order birthday cake", false, null)]
    [InlineData("Pick up Jordan’s birthday cake", false, null)]
    [InlineData("Holiday party", false, null)]
    [InlineData("Jordan’s birthday", true, "Jordan")]
    public void APartysTitleSaysWhoseItIs(string title, bool party, string? person)
    {
        Assert.Equal(party, OccasionWords.IsParty(title, allDay: false));
        if (party)
        {
            Assert.Equal(person, OccasionWords.PartyPerson(title));
        }
    }

    [Fact]
    public void AnAllDayBirthdayIsNotAParty() => Assert.False(OccasionWords.IsParty("Jordan’s birthday", allDay: true));

    [Theory]
    [InlineData("Jordan", "Jordan Sample", true)]
    [InlineData("Jordan Sample", "jordan sample", true)]
    [InlineData("Jordan Sample", "Jordan Other", false)]
    [InlineData("Jordan", "Casey", false)]
    public void TheSamePersonIsKnownByAFirstName(string one, string other, bool same) => Assert.Equal(same, OccasionWords.SamePerson(one, other));

    [Theory]
    [InlineData("2017-01-03", 1, 3)]
    [InlineData("--01-03", 1, 3)]
    [InlineData("20170103", 1, 3)]
    [InlineData("2017-01-03T00:00:00.000Z", 1, 3)]
    public void AContactsDateReadsHoweverThePhoneKeptIt(string stored, int month, int day)
    {
        var read = ContactBirthday.Read("Jordan Sample", stored, starred: true);

        Assert.Equal((month, day), (read!.Month, read.Day));
    }

    [Theory]
    [InlineData("soon")]
    [InlineData("--13-40")]
    [InlineData("")]
    public void ADateThatWontReadIsNoBirthday(string stored) => Assert.Null(ContactBirthday.Read("Jordan Sample", stored, starred: true));
}
