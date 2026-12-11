using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The three cases of an incoming occasion, over invented events: new and free, a copy of something already there (changed only
/// when its details differ), and a hold that a message fills. The latest information is the most correct, wherever the existing
/// event came from, so nothing here asks who made it.
/// </summary>
public class EventPlannerTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateOnly Day = new(2026, 9, 17);

    private static ExtractedEvent Event(string title, TimeOnly? at = null, TimeOnly? until = null, string? location = null,
        EventConfidence confidence = EventConfidence.High, EventRepeat? repeat = null) =>
        new(title, Day, at, until, null, location, repeat, null, confidence);

    private static ExistingEvent Existing(string title, TimeOnly? at, TimeOnly? until = null, string? location = null, string id = "e1")
    {
        var slot = EventSlot.Resolve(Event(title, at, until), Zone);
        return new ExistingEvent(id, "ada-cal", title, Day, slot.Start, slot.End, slot.AllDay, location, false);
    }

    private static EventDecision Decide(ExtractedEvent ev, params ExistingEvent[] onTheDay) =>
        EventPlanner.Decide(ev, EventSlot.Resolve(ev, Zone), onTheDay);

    [Fact]
    public void NothingThereMeansANewEvent() =>
        Assert.IsType<EventDecision.Create>(Decide(Event("Picture day"), Existing("Dentist", new TimeOnly(9, 0))));

    [Fact]
    public void ACopyWithNothingChangedChangesNothing()
    {
        var decision = Decide(Event("Otters practice", new TimeOnly(16, 30), new TimeOnly(17, 30)), Existing("Otters practice", new TimeOnly(16, 30), new TimeOnly(17, 30)));

        Assert.IsType<EventDecision.NoChange>(decision);
    }

    [Fact]
    public void ADifferentWordingOfTheSameThingIsTheSameEvent()
    {
        var decision = Decide(Event("Otters soccer practice", new TimeOnly(16, 30)), Existing("Soccer practice", new TimeOnly(16, 30)));

        Assert.IsType<EventDecision.NoChange>(decision);
    }

    [Fact]
    public void AChangedTimeUpdatesTheExistingEventAndSaysWhatMoved()
    {
        var decision = Assert.IsType<EventDecision.Update>(Decide(
            Event("Otters practice", new TimeOnly(17, 0), new TimeOnly(18, 0)), Existing("Otters practice", new TimeOnly(16, 30), new TimeOnly(17, 30))));

        Assert.Equal("e1", decision.Existing.Id);
        Assert.Equal(["start", "end"], decision.Changed);
    }

    [Fact]
    public void AMessageThatStatesNoEndNeverShortensTheEventThatHasOne()
    {
        var decision = Decide(Event("Otters practice", new TimeOnly(16, 30), location: "Field 2"), Existing("Otters practice", new TimeOnly(16, 30), new TimeOnly(18, 0)));

        var update = Assert.IsType<EventDecision.Update>(decision);
        Assert.Equal(["location"], update.Changed);
        Assert.Equal(new TimeOnly(18, 0), TimeOnly.FromDateTime(update.Slot.End.DateTime));
    }

    [Fact]
    public void ALocationTheMessageDoesNotStateIsLeftAlone() =>
        Assert.IsType<EventDecision.NoChange>(Decide(Event("Otters practice", new TimeOnly(16, 30)), Existing("Otters practice", new TimeOnly(16, 30), new TimeOnly(17, 30), "Field 2")));

    [Fact]
    public void ATitleAloneNeverRenamesSomeonesEvent() =>
        Assert.IsType<EventDecision.NoChange>(Decide(Event("Otters soccer practice, Field 2", new TimeOnly(16, 30)), Existing("Soccer", new TimeOnly(16, 30), new TimeOnly(17, 30))));

    [Theory]
    [InlineData("Hold")]
    [InlineData("TBD")]
    [InlineData("hold: soccer?")]
    public void AHoldOnTheDayIsFilledByTheMessageWhateverItsWords(string hold)
    {
        var update = Assert.IsType<EventDecision.Update>(Decide(Event("Otters practice", new TimeOnly(16, 30)), Existing(hold, new TimeOnly(16, 0), new TimeOnly(17, 0))));

        Assert.Contains("title", update.Changed);
    }

    [Fact]
    public void AnAllDayHoldIsFilledByATimedEvent() =>
        Assert.IsType<EventDecision.Update>(Decide(Event("Recital", new TimeOnly(18, 0)), Existing("Hold", null)));

    [Fact]
    public void AnUnrelatedEventAtTheSameTimeIsNotAMatch() =>
        Assert.IsType<EventDecision.Create>(Decide(Event("Recital", new TimeOnly(18, 0)), Existing("Dentist", new TimeOnly(18, 0))));

    [Fact]
    public void AGuessIsNeverWrittenWithoutAskingFirst()
    {
        var decision = Assert.IsType<EventDecision.Confirm>(Decide(Event("Maybe a game", confidence: EventConfidence.Low)));

        Assert.Equal(ConfirmReason.Unsure, decision.Reason);
    }

    [Fact]
    public void AnUpdateToAnExistingEventNeedsAHighConfidenceOrAnAsk()
    {
        var decision = Assert.IsType<EventDecision.Confirm>(Decide(
            Event("Otters practice", new TimeOnly(17, 0), confidence: EventConfidence.Medium), Existing("Otters practice", new TimeOnly(16, 30))));

        Assert.Equal(ConfirmReason.ChangesAnEvent, decision.Reason);
        Assert.Equal("e1", decision.Existing!.Id);
    }

    [Fact]
    public void AMediumConfidenceNewEventIsWritten() =>
        Assert.IsType<EventDecision.Create>(Decide(Event("Picture day", confidence: EventConfidence.Medium)));

    [Fact]
    public void ASeriesAlreadyThereIsNotMadeTwiceAndNeverRewritten()
    {
        var repeat = new EventRepeat(1, "WEEKLY", ["TH"], new DateOnly(2026, 11, 19), null);

        var decision = Decide(Event("Otters practice", new TimeOnly(17, 30), repeat: repeat), Existing("Otters practice", new TimeOnly(16, 30)));

        Assert.IsType<EventDecision.NoChange>(decision);
    }
}

public class CalendarGuardTests
{
    private static readonly EventHousehold Household = new(
        [new ChildCalendar(new ChildProfile("Ada", ["Otters"]), "ada-cal@example.com"), new ChildCalendar(new ChildProfile("Bea", []), null)],
        "family@example.com", TimeZoneInfo.Utc);

    [Fact]
    public void OnlyTheGirlsAndTheFamilyCalendarsMayBeWrittenTo()
    {
        Household.RequireWritable("ada-cal@example.com");
        Household.RequireWritable("family@example.com");
        Assert.Throws<CalendarRefusedException>(() => Household.RequireWritable("work-outlook@example.com"));
        Assert.Throws<CalendarRefusedException>(() => Household.RequireWritable("dad@example.com"));
        Assert.Throws<CalendarRefusedException>(() => Household.RequireWritable(null));
    }

    [Fact]
    public void AGirlWithACalendarGetsHerOwnAndAnyoneElseTheFamilys()
    {
        Assert.Equal(["ada-cal@example.com"], Household.TargetsFor(new ChildMatch(["Ada"])));
        Assert.Equal(["family@example.com"], Household.TargetsFor(new ChildMatch([])));
        Assert.Equal(["family@example.com"], Household.TargetsFor(new ChildMatch(["Bea"])));
    }

    [Fact]
    public void TwoGirlsWithCalendarsGetBothAndNeverTheSameOneTwice()
    {
        var house = Household with { Children = [.. Household.Children, new ChildCalendar(new ChildProfile("Cy", []), "ada-cal@example.com")] };

        Assert.Equal(["ada-cal@example.com"], house.TargetsFor(new ChildMatch(["Ada", "Cy"])));
    }

    [Fact]
    public void NoFamilyCalendarAndNobodyPlacedMeansNowhere() =>
        Assert.Empty((Household with { FamilyCalendarId = null }).TargetsFor(new ChildMatch([])));
}

public class ChangeBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 8, 0, 0, TimeSpan.Zero);

    private static EventSnapshot Snap(string title, int hour) =>
        new(title, false, Now.AddHours(hour), Now.AddHours(hour + 1), null, null);

    [Fact]
    public void ACreatedEventIsUndoneByDeletingIt()
    {
        var book = PostChangeBook.Empty.Record(new ChangeEntry("c1", Now, ChangeKind.Created, "ada-cal", "e1", "m1", null, Snap("Picture day", 1), false));

        Assert.Equal(new UndoPlan.Delete("ada-cal", "e1"), book.PlanUndo("c1"));
    }

    [Fact]
    public void AnUpdatedEventIsUndoneByPuttingTheOldValuesBack()
    {
        var before = Snap("Practice", 1);
        var book = PostChangeBook.Empty.Record(new ChangeEntry("c1", Now, ChangeKind.Updated, "ada-cal", "e1", "m1", before, Snap("Practice", 2), false));

        Assert.Equal(new UndoPlan.Restore("ada-cal", "e1", before), book.PlanUndo("c1"));
    }

    [Fact]
    public void AnUndoneOrUnknownChangeHasNoPlan()
    {
        var book = PostChangeBook.Empty.Record(new ChangeEntry("c1", Now, ChangeKind.Created, "ada-cal", "e1", "m1", null, Snap("x", 1), false)).MarkUndone("c1");

        Assert.Null(book.PlanUndo("c1"));
        Assert.Null(book.PlanUndo("nope"));
    }

    [Fact]
    public void ASourceSeenIsNotReadAgain()
    {
        var book = PostChangeBook.Empty.MarkSeen("m1", Now);

        Assert.True(book.WasSeen("m1"));
        Assert.False(book.WasSeen("m2"));
    }

    [Fact]
    public void OldEntriesAreLetGoButRecentOnesAndPendingAsksStay()
    {
        var old = new ChangeEntry("old", Now.AddDays(-100), ChangeKind.Created, "c", "e", "m", null, Snap("a", 1), false);
        var recent = old with { Id = "recent", At = Now.AddDays(-5) };
        var book = PostChangeBook.Empty.Record(old).Record(recent).MarkSeen("old-m", Now.AddDays(-100)).MarkSeen("new-m", Now.AddDays(-1));

        var pruned = book.Prune(Now);

        Assert.Equal(["recent"], pruned.Entries.Select(entry => entry.Id));
        Assert.False(pruned.WasSeen("old-m"));
        Assert.True(pruned.WasSeen("new-m"));
    }

    [Fact]
    public void TheBookRoundTripsAndABrokenOneReadsAsEmpty()
    {
        var book = PostChangeBook.Empty
            .Record(new ChangeEntry("c1", Now, ChangeKind.Updated, "ada-cal", "e1", "m1", Snap("A", 1), Snap("B", 2), false))
            .MarkSeen("m1", Now)
            .AddPending(new PendingEvent("p1", "m1", Now, "ada-cal", "e9", ConfirmReason.Unsure, new ExtractedEvent("Game", new DateOnly(2026, 9, 20), null, null, null, null, null, null, EventConfidence.Low)));

        var back = PostChangeBookCodec.Decode(PostChangeBookCodec.Encode(book));

        Assert.Equal(book.Entries, back.Entries);
        Assert.True(back.WasSeen("m1"));
        Assert.Equal("Game", Assert.Single(back.Pending).Event.Title);
        Assert.Empty(PostChangeBookCodec.Decode("{nope").Entries);
        Assert.Empty(PostChangeBookCodec.Decode(null).Entries);
    }
}
