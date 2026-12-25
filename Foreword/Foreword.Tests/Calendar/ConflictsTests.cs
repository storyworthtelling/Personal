using Foreword.Domain.Calendar;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.Calendar;

/// <summary>
/// The conflict dog-ear (Release 2, the owner's approved mock-up): two of your own things at once, a child's event
/// ending with no adult free to collect them, and a drive that can't be made. Alex and Sam are the adults; Riley
/// and Jo are children. Alex is this phone's owner.
/// </summary>
public class ConflictsTests
{
    private static readonly DateOnly Day = new(2026, 12, 23);

    private static CalendarEvent At(PersonColumn[] who, int h1, int m1, int h2, int m2, string title,
        string? location = null, EventKind kind = EventKind.Normal) => new()
    {
        Title = title,
        Location = location,
        Columns = who,
        Kind = kind,
        Start = Day.ToDateTime(new TimeOnly(h1, m1)),
        End = Day.ToDateTime(new TimeOnly(h2, m2)),
    };

    private static readonly PersonColumn[] Adults = [Household.Alex, Household.Sam];
    private static readonly PersonColumn[] Children = [Household.Riley, Household.Jo];

    private static IReadOnlyList<Conflict> Find(IReadOnlyList<CalendarEvent> events, Func<string, string, int?>? drive = null) =>
        Conflicts.Find(Day, events, Household.Alex, Adults, Children, "Home", drive ?? ((_, _) => null));

    [Fact]
    public void TwoOfYourOwnThingsAtOnce()
    {
        var conflict = Assert.Single(Find([
            At([Household.Alex], 15, 0, 15, 45, "Dentist"),
            At([Household.Alex, Household.Riley], 15, 0, 16, 0, "Riley’s recital"),
        ]));

        Assert.Equal(ConflictKind.Overlap, conflict.Kind);
        Assert.Equal("Two things at once", conflict.Headline);
        Assert.Equal("Dentist and Riley’s recital, both at 3:00 pm.", conflict.Detail);
    }

    [Fact]
    public void OneRunningIntoTheNextSaysWhen()
    {
        var conflict = Assert.Single(Find([
            At([Household.Alex], 14, 0, 15, 30, "Budget review"),
            At([Household.Alex], 15, 0, 16, 0, "Dentist"),
        ]));

        Assert.Equal("Budget review runs into Dentist at 3:00 pm.", conflict.Detail);
    }

    /// <summary>A work block holds the meetings inside it; Foreword's own Task time and all-day entries aren't clashes.</summary>
    [Fact]
    public void WorkAllDayAndTaskTimeAreNotClashes()
    {
        Assert.Empty(Find([
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
            At([Household.Alex], 10, 0, 11, 0, "Standup"),
            new CalendarEvent { Title = "Holiday", IsAllDay = true, Columns = [Household.Alex], Start = Day.ToDateTime(TimeOnly.MinValue), End = Day.AddDays(1).ToDateTime(TimeOnly.MinValue) },
            new CalendarEvent
            {
                Title = "Task time", Columns = [Household.Alex], TaskTimeKey = "fw-task-time:a:b:0",
                Start = Day.ToDateTime(new TimeOnly(10, 30)), End = Day.ToDateTime(new TimeOnly(11, 0)),
            },
        ]));
    }

    /// <summary>Only your own column: Sam's double booking is Sam's to notice.</summary>
    [Fact]
    public void SomeoneElsesClashIsNotYours()
    {
        Assert.Empty(Find([
            At([Household.Sam], 15, 0, 16, 0, "Vet"),
            At([Household.Sam], 15, 30, 16, 0, "Call"),
        ]));
    }

    [Fact]
    public void NobodyFreeToCollectAChild()
    {
        var conflict = Assert.Single(Find([
            At([Household.Riley], 15, 30, 16, 30, "Swim", "Aquatic Center"),
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
            At([Household.Sam], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
        ]));

        Assert.Equal(ConflictKind.Pickup, conflict.Kind);
        Assert.Equal("Nobody picks Riley up", conflict.Headline);
        Assert.Equal("Swim ends at 4:30 pm, and Alex and Sam are both busy then.", conflict.Detail);
    }

    [Fact]
    public void OneAdultFreeIsEnough()
    {
        Assert.Empty(Find([
            At([Household.Riley], 15, 30, 16, 30, "Swim", "Aquatic Center"),
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
        ]));
    }

    /// <summary>An adult going along is the ride home; a child's event at home needs no collecting.</summary>
    [Fact]
    public void AnAdultAlongOrNoPlaceIsNoGap()
    {
        Assert.Empty(Find([
            At([Household.Riley, Household.Sam], 15, 30, 16, 30, "Swim", "Aquatic Center"),
            At([Household.Jo], 15, 30, 16, 30, "Piano"),
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
        ]));
    }

    /// <summary>"Not a problem" lets a pickup go for good, so its key carries no date: the same lesson every week is one conflict.</summary>
    [Fact]
    public void APickupsKeyIsTheSameEveryWeek()
    {
        var events = new[]
        {
            At([Household.Riley], 15, 30, 16, 30, "Swim", "Aquatic Center"),
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
            At([Household.Sam], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
        };

        var thisWeek = Find(events).Single().Key;
        var nextWeek = Conflicts.Find(Day.AddDays(7), events, Household.Alex, Adults, Children, "Home", (_, _) => null).Single().Key;

        Assert.Equal(thisWeek, nextWeek);
    }

    [Fact]
    public void ADriveThatCantBeMade()
    {
        var conflict = Assert.Single(Find([
            At([Household.Sam], 17, 0, 17, 40, "Vet — Biscuit", "Maple Vets"),
            At([Household.Sam, Household.Riley], 18, 0, 19, 0, "Soccer practice", "Veterans Park"),
        ], (from, to) => to == "Veterans Park" ? 25 : 10));

        Assert.Equal(ConflictKind.Drive, conflict.Kind);
        Assert.Equal("Not enough time to get there", conflict.Headline);
        Assert.Equal("Vet — Biscuit ends at 5:40 pm and it’s 25 minutes to Soccer practice. Sam would be 5 minutes late.", conflict.Detail);
    }

    /// <summary>Children are driven, so their late drive is the adult's conflict, said once.</summary>
    [Fact]
    public void AChildsDriveIsNotSaidTwice()
    {
        var conflicts = Find([
            At([Household.Riley], 15, 0, 17, 50, "Party", "Bowling Alley"),
            At([Household.Riley], 18, 0, 19, 0, "Soccer practice", "Veterans Park"),
        ], (_, _) => 25);

        Assert.Empty(conflicts);
    }

    [Fact]
    public void ALateDriveSaysHowLate()
    {
        var soccer = At([Household.Sam], 18, 0, 19, 0, "Soccer practice", "Veterans Park");
        var travel = TravelPlan.For([At([Household.Sam], 17, 0, 17, 40, "Vet", "Maple Vets"), soccer], "Home", (_, _) => 25)[1];

        Assert.True(travel.Unreachable);
        Assert.Equal(5, travel.Late);
        Assert.Equal("25 min · 5 min late", TravelWords.Band(travel));
    }

    [Fact]
    public void AnOnTimeDriveSaysWhenToLeave()
    {
        var travel = TravelPlan.For([At([Household.Sam], 18, 0, 19, 0, "Soccer practice", "Veterans Park")], "Home", (_, _) => 25).Single();

        Assert.Equal(0, travel.Late);
        Assert.Equal("25 min · leave 5:35", TravelWords.Band(travel));
    }

    [Fact]
    public void ConflictsComeInTimeOrder()
    {
        var conflicts = Find([
            At([Household.Riley], 15, 30, 16, 30, "Swim", "Aquatic Center"),
            At([Household.Alex], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
            At([Household.Sam], 9, 0, 17, 0, "Work", kind: EventKind.WorkBlock),
            At([Household.Alex], 11, 0, 12, 0, "Dentist"),
            At([Household.Alex], 11, 0, 12, 0, "Lunch"),
        ]);

        Assert.Equal([ConflictKind.Overlap, ConflictKind.Pickup], conflicts.Select(conflict => conflict.Kind));
    }
}
