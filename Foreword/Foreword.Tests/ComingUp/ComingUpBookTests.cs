using Foreword.Domain.Chores;
using Foreword.Domain.ComingUp;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.ComingUp;

/// <summary>When a thing is said, once a week ahead and again on the day, and when a gift is asked for.</summary>
public class ComingUpBookTests
{
    private static readonly DateOnly Sat27 = new(2025, 12, 27);
    private static readonly DateOnly Sat3 = new(2026, 1, 3);

    private static Occasion One(string title, DateOnly on, bool household = false, string? source = null, GiftFor gift = GiftFor.Nobody, string? person = null,
        OccasionKind kind = OccasionKind.Birthday) =>
        new(source ?? title, kind, title, on, household, person, gift);

    private static ComingUpBook Told(ComingUpBook book, DateOnly today, params Occasion[] found) => book.Heard(found, today);

    private static readonly ComingUpBook Running = ComingUpBook.Empty.Heard([], Sat27.AddDays(-60));

    [Fact]
    public void AThingIsSaidAWeekAheadThenOnTheDayAndNotBetween()
    {
        var robin = One("Robin turns 9", Sat3);
        var book = Told(Running, Sat27.AddDays(-3), robin);
        Assert.Empty(book.Lines(Sat27.AddDays(-1), 6));

        var ahead = Told(book, Sat27, robin);
        var line = Assert.Single(ahead.Lines(Sat27, 6));
        Assert.Equal(("Sat 3", "Robin turns 9"), (line.Day, line.Text));

        var said = ahead.Said([line], Sat27);
        Assert.Empty(said.Lines(Sat27.AddDays(1), 6));
        Assert.Equal("Today", Assert.Single(said.Lines(Sat3, 6)).Day);
        Assert.Empty(said.Lines(Sat3.AddDays(1), 6));
    }

    [Fact]
    public void AMorningThatNeverLandedLeavesItToBeSaidTheNextOneUnmarked()
    {
        var book = Told(Running, Sat27.AddDays(-3), One("Robin turns 9", Sat3));

        Assert.Equal("Robin turns 9", Assert.Single(book.Lines(Sat27.AddDays(1), 6)).Text);
    }

    [Fact]
    public void AThingHeardOfLateIsSaidTheNextMorningAsJustAdded()
    {
        var concert = One("Winter concert, 6:30 pm · Robin", Sat27.AddDays(3));

        Assert.Equal(("Tue 30", "Winter concert, 6:30 pm · Robin · just added"),
            Assert.Single(Told(Running, Sat27, concert).Lines(Sat27, 6)) is var line ? (line.Day, line.Text) : default);
    }

    [Fact]
    public void OnTheFirstMorningNothingIsJustAdded()
    {
        var book = Told(ComingUpBook.Empty, Sat27, One("Winter concert", Sat27.AddDays(3)));

        Assert.Equal("Winter concert", Assert.Single(book.Lines(Sat27, 6)).Text);
    }

    [Fact]
    public void TodaysComeFirstAndWhatWasJustAddedLast()
    {
        var book = Told(Told(Running, Sat27.AddDays(-5), One("Robin turns 9", Sat3, true), One("Quiz", Sat27)), Sat27,
            One("Robin turns 9", Sat3, true), One("Quiz", Sat27), One("Concert", Sat27.AddDays(3)));

        Assert.Equal(["Today", "Sat 3", "Tue 30"], book.Lines(Sat27, 6).Select(line => line.Day));
    }

    [Fact]
    public void WhenMoreFallTogetherThanFitTheHouseholdsComeFirstAndTheRestAreCounted()
    {
        Occasion[] found = [One("A’s birthday", Sat3), One("B’s birthday", Sat3), One("C’s birthday", Sat3), One("Robin turns 9", Sat3, household: true)];
        var book = Told(Running, Sat27.AddDays(-5), found);

        var lines = book.Lines(Sat27, 3);

        Assert.Equal(["Robin turns 9", "A’s birthday", "And 2 more"], lines.Select(line => line.Text));

        // The counted ones were not said, so the next morning says them.
        Assert.Equal(["B’s birthday", "C’s birthday"], book.Said(lines, Sat27).Lines(Sat27.AddDays(1), 3).Select(line => line.Text));
    }

    [Fact]
    public void AMovedEventIsSaidAgain()
    {
        var book = Told(Running, Sat27.AddDays(-5), One("Concert", Sat3, source: "event:1"));
        book = book.Said(book.Lines(Sat27, 6), Sat27);

        var moved = Told(book, Sat27.AddDays(1), One("Concert", Sat3.AddDays(1), source: "event:1"));

        Assert.Equal("Sun 4", Assert.Single(moved.Lines(Sat27.AddDays(1), 6)).Day);
    }

    [Fact]
    public void AnOccasionNotToBePrintedIsNotSaid()
    {
        var book = Told(Running, Sat27.AddDays(-5), One("Party", Sat3) with { Printed = false });

        Assert.Empty(book.Lines(Sat27, 6));
    }

    [Fact]
    public void TheBookSurvivesAWriteAndAnUnreadableOneIsEmpty()
    {
        var book = Told(Running, Sat27, One("Robin turns 9", Sat3));

        Assert.Equal(book.Lines(Sat27, 6), ComingUpBook.Read(book.Write()).Lines(Sat27, 6));
        Assert.Empty(ComingUpBook.Read("{nope").Found);
    }

    // ---- gifts ----

    private static readonly Occasion Robin = One("Robin turns 9", Sat3, true, "birthday:robin", GiftFor.Household, "Robin");
    private static readonly Occasion Party = One("Jordan’s birthday party, 2:00 pm", Sat3, false, "event:1", GiftFor.HouseholdMine, "Jordan", OccasionKind.Party);

    private static GiftPlan Plan(ComingUpBook book, DateOnly today, IReadOnlyList<Occasion> found, IReadOnlyList<ForewordTask>? own = null, IReadOnlyList<SharedChore>? chores = null, bool readAll = true) =>
        GiftTasks.Plan(book.Heard(found, today), own ?? [], chores ?? [], today, "alex", readAll);

    [Fact]
    public void AGiftIsAskedForAWeekAheadAndSaysWhatItIsFor()
    {
        Assert.Empty(Plan(Running, Sat27.AddDays(-1), [Robin]).Chores);

        var chore = Assert.Single(Plan(Running, Sat27, [Robin]).Chores);

        Assert.Equal("Get a gift for Robin", chore.Task.Title);
        Assert.Equal("Birthday Sat 3 Jan", chore.Task.About);
        Assert.Null(chore.Task.Due); // it prints from the first morning, so it can be done early
        Assert.Null(chore.AssigneeId); // whoever has the minutes
    }

    [Fact]
    public void APartyHeardOfLateIsAskedForThatMorning()
    {
        var chore = Assert.Single(Plan(Running, Sat3.AddDays(-2), [Party]).Chores);

        Assert.Equal("Party Sat 3 Jan", chore.Task.About);
        Assert.Equal("alex", chore.AssigneeId);
    }

    [Fact]
    public void AGiftForTheOtherAdultStaysOnYourOwnList()
    {
        var plan = Plan(Running, Sat27, [Robin with { Gift = GiftFor.Own, Person = "Sam", Source = "birthday:sam" }]);

        Assert.Empty(plan.Chores);
        Assert.Equal("Get a gift for Sam", Assert.Single(plan.Tasks).Title);
    }

    [Fact]
    public void ABirthdayAndItsPartyAreOneGift()
    {
        var birthday = One("Jordan Sample’s birthday", Sat3.AddDays(-1), false, "birthday:jordan", GiftFor.HouseholdMine, "Jordan Sample");

        Assert.Single(Plan(Running, Sat27, [birthday, Party]).Chores);
    }

    [Fact]
    public void AGiftTheOtherPhoneAlreadyAskedForIsNotAskedForAgain()
    {
        var theirs = Assert.Single(Plan(Running, Sat27, [Party]).Chores);

        var plan = Plan(Running, Sat27, [One("Jordan Sample’s birthday", Sat3, false, "birthday:jordan", GiftFor.HouseholdMine, "Jordan Sample")], chores: [theirs]);

        Assert.Empty(plan.Chores);
    }

    [Fact]
    public void BothPhonesNameTheSameGiftTheSame()
    {
        Assert.Equal(Plan(Running, Sat27, [Robin]).Chores[0].Id, Plan(ComingUpBook.Empty, Sat27, [Robin]).Chores[0].Id);
    }

    [Fact]
    public void AGiftDeletedOrCheckedOffIsNotAskedForAgain()
    {
        var first = Plan(Running, Sat27, [Robin]);

        Assert.Empty(Plan(first.Book, Sat27.AddDays(1), [Robin]).Chores);
    }

    [Fact]
    public void APartyThatMovesMovesTheLineAndOneCalledOffTakesTheTaskAway()
    {
        var first = Plan(Running, Sat27, [Party]);
        var held = first.Chores;

        var moved = Plan(first.Book, Sat27.AddDays(1), [Party with { On = Sat3.AddDays(1) }], chores: held);
        Assert.Equal("Party Sun 4 Jan", Assert.Single(moved.Chores).Task.About);

        var off = Plan(first.Book, Sat27.AddDays(1), [], chores: held);
        Assert.Equal(held[0].Id, Assert.Single(off.Gone).Id);

        Assert.Empty(Plan(first.Book, Sat27.AddDays(1), [], chores: held, readAll: false).Gone);
        Assert.Empty(Plan(first.Book, Sat27.AddDays(1), [], chores: [held[0] with { DoneOn = Sat27 }]).Gone);
    }

    [Fact]
    public void APartyThatNamesNobodyStillAsks()
    {
        Assert.Equal("Get a gift for the birthday party", Assert.Single(Plan(Running, Sat27, [Party with { Person = null }]).Chores).Task.Title);
    }

    [Fact]
    public void ThePostItSaysWhatTheGiftIsFor()
    {
        var task = Assert.Single(Plan(Running, Sat27, [Robin with { Gift = GiftFor.Own }]).Tasks);

        Assert.Equal("Birthday Sat 3 Jan", TaskBoard.Line(task));
        Assert.Equal("Birthday Sat 3 Jan", Assert.Single(TaskPlacement.ForToday([task], Sat27, _ => 0, AwayPause.None)).Note);

        var chore = new SharedChore { Task = task, AssigneeId = "alex" };
        var names = new Dictionary<string, string> { ["alex"] = "Alex" };
        Assert.Equal("For Alex · Birthday Sat 3 Jan", Assert.Single(TaskBoard.Shared(ChoreListing.Rows([chore], names, Sat27))).Line);
        Assert.Equal("20 min · Birthday Sat 3 Jan", Assert.Single(ChoreLines.For([chore], Sat27, "alex", HouseholdAway.None)).Note);
    }
}
