using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

public class ConflictCheckTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateOnly Day = new(2026, 9, 17);

    private static EventSlot Slot(int hour, int minutes = 60)
    {
        var start = new DateTimeOffset(2026, 9, 17, hour, 0, 0, TimeSpan.FromHours(-5));
        return new EventSlot(false, start, start.AddMinutes(minutes), Day, Day);
    }

    private static ExistingEvent Event(string title, int hour, int minutes = 60, string? place = null, bool allDay = false, string id = "e1")
    {
        var slot = Slot(hour, minutes);
        return new ExistingEvent(id, "cal@example.com", title, Day, slot.Start, slot.End, allDay, place, false);
    }

    [Fact]
    public void AnOverlappingEventIsAConflict()
    {
        var conflict = ConflictCheck.Find(Slot(16), null, [Event("Piano", 16, 30)], [], new Dictionary<(string, string), int>());

        Assert.Equal(ClashKind.Overlap, conflict!.Kind);
        Assert.Equal("Piano", conflict.Title);
    }

    [Fact]
    public void BackToBackIsNotAnOverlap()
    {
        Assert.Null(ConflictCheck.Find(Slot(17), null, [Event("Piano", 16)], [], new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void AnAllDayEventNeverConflicts()
    {
        Assert.Null(ConflictCheck.Find(Slot(16), null, [Event("Holiday", 0, 1440, allDay: true)], [], new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void AnAllDayOccasionIsNeverChecked()
    {
        var allDay = new EventSlot(true, Slot(0).Start, Slot(0).Start.AddDays(1), Day, Day.AddDays(1));
        Assert.Null(ConflictCheck.Find(allDay, null, [Event("Piano", 16)], [], new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void WhenEveryParentIsBusyNobodyCanTakeHer()
    {
        var parents = new IReadOnlyList<ExistingEvent>[] { [Event("Meeting", 16)], [Event("Clinic", 15, 120, id: "e2")] };

        var conflict = ConflictCheck.Find(Slot(16), null, [], parents, new Dictionary<(string, string), int>());

        Assert.Equal(ClashKind.NobodyCanTake, conflict!.Kind);
    }

    [Fact]
    public void OneFreeParentIsEnough()
    {
        var parents = new IReadOnlyList<ExistingEvent>[] { [Event("Meeting", 16)], [] };

        Assert.Null(ConflictCheck.Find(Slot(16), null, [], parents, new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void NoParentCalendarsMeansNothingIsSaidAboutParents()
    {
        Assert.Null(ConflictCheck.Find(Slot(16), null, [], [], new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void ADriveLongerThanTheGapIsAConflict()
    {
        var before = Event("Soccer", 15, place: "Field A");
        var drives = new Dictionary<(string, string), int> { [("Field A", "Gym B")] = 45 };

        var conflict = ConflictCheck.Find(Slot(16), "Gym B", [before], [], drives);

        Assert.Equal(ClashKind.TooFarApart, conflict!.Kind);
        Assert.Equal("Soccer", conflict.Title);
    }

    [Fact]
    public void ADriveThatFitsTheGapIsNot()
    {
        var before = Event("Soccer", 14, place: "Field A");
        var drives = new Dictionary<(string, string), int> { [("Field A", "Gym B")] = 20 };

        Assert.Null(ConflictCheck.Find(Slot(16), "Gym B", [before], [], drives));
    }

    [Fact]
    public void ADriveToTheNextEventIsCheckedToo()
    {
        var after = Event("Dentist", 17, place: "Clinic");
        var drives = new Dictionary<(string, string), int> { [("Gym B", "Clinic")] = 90 };

        Assert.Equal(ClashKind.TooFarApart, ConflictCheck.Find(Slot(16), "Gym B", [after], [], drives)!.Kind);
    }

    [Fact]
    public void AnUnknownDriveIsNotAConflict()
    {
        var before = Event("Soccer", 15, place: "Field A");

        Assert.Null(ConflictCheck.Find(Slot(16), "Gym B", [before], [], new Dictionary<(string, string), int>()));
    }

    [Fact]
    public void OnlyTheNeighboursNeedADriveAsked()
    {
        var events = new[] { Event("Early", 9, place: "Far away", id: "a"), Event("Soccer", 15, place: "Field A", id: "b"), Event("Dentist", 18, place: "Clinic", id: "c") };

        var pairs = ConflictCheck.DrivesNeeded(Slot(16), "Gym B", events);

        Assert.Equal([("Field A", "Gym B"), ("Gym B", "Clinic")], pairs);
    }

    [Fact]
    public void NoPlaceNeedsNoDrive()
    {
        Assert.Empty(ConflictCheck.DrivesNeeded(Slot(16), null, [Event("Soccer", 15, place: "Field A")]));
    }
}
