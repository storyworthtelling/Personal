using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>The Tasks screen as a board of post-its (Phase 2 design, the owner's approved mock-up).</summary>
public class TaskBoardTests
{
    private static ForewordTask Task(string title, TaskKind kind = TaskKind.Once, TaskBand? when = null, DateOnly? doneOn = null, int? minutes = null) => new()
    {
        Id = title,
        Title = title,
        Kind = kind,
        When = when,
        DoneOn = doneOn,
        Minutes = minutes,
    };

    [Fact]
    public void TasksAreLaidUnderTheirBandsInTheDaysOrderAndAnEmptyBandIsLeftOff()
    {
        var bands = TaskBoard.Lay([
            Task("Pack the swim bag", when: TaskBand.Evening),
            Task("Call the dentist", when: TaskBand.Morning),
            Task("Water the ferns", when: TaskBand.Morning),
        ]);

        Assert.Equal(["Morning", "Evening"], bands.Select(band => band.Heading));
        Assert.Equal(["Call the dentist", "Water the ferns"], bands[0].Notes.Select(note => note.Title));
    }

    [Fact]
    public void ARepeatingTaskIsTheRepeatingPaperAndTheRestAreTheYellow()
    {
        var notes = TaskBoard.Lay([
            Task("Water the ferns", TaskKind.Rule, TaskBand.Morning),
            Task("Mow the lawn", TaskKind.Smart, TaskBand.Morning),
            Task("Call the dentist", when: TaskBand.Morning),
        ]).Single().Notes;

        Assert.Equal([PostItPaper.Repeating, PostItPaper.Yellow, PostItPaper.Yellow], notes.Select(note => note.Paper));
    }

    [Fact]
    public void ATaskThePageTickedOffIsStruckAndGoesToTheFootOfItsBand()
    {
        var notes = TaskBoard.Lay([
            Task("Order the cake", when: TaskBand.Morning, doneOn: new DateOnly(2026, 12, 19)),
            Task("Call the dentist", when: TaskBand.Morning),
        ]).Single().Notes;

        Assert.Equal("Call the dentist", notes[0].Title);
        Assert.True(notes[1].Done);
        Assert.Equal("Checked off on the page — won’t print", notes[1].Line);
    }

    [Fact]
    public void ANoteSaysItsMinutes()
    {
        var note = TaskBoard.Lay([Task("Call the dentist", when: TaskBand.Morning, minutes: 10)]).Single().Notes.Single();

        Assert.EndsWith("10 min", note.Line);
    }

    [Fact]
    public void AJobInPartsIsOneStackedNoteSayingWhoItsForAndThePartsLeft()
    {
        var rows = new[]
        {
            new ChoreRow("g", "Clean out the garage", "1 hr 30 min", "For Sam", false, false),
            new ChoreRow("g1", "Sort the shelves", "30 min", "For Sam", true, true),
            new ChoreRow("g2", "Sweep", "30 min", "For Sam", true, false),
            new ChoreRow("g3", "Take the boxes", "30 min", "Not planned yet", true, false),
            new ChoreRow("b", "Wash the car", "45 min", "For Lee", false, false),
        };

        var notes = TaskBoard.Shared(rows);

        Assert.Equal(["Clean out the garage", "Wash the car"], notes.Select(note => note.Title));
        Assert.Equal(2, notes[0].Parts);
        Assert.Equal("For Sam · 1 hr 30 min · 2 parts left", notes[0].Line);
        Assert.Equal(0, notes[1].Parts);
        Assert.Equal("For Lee · 45 min", notes[1].Line);
        Assert.All(notes, note => Assert.Equal(PostItPaper.Shared, note.Paper));
    }

    [Fact]
    public void ADoneChoreIsStruck()
    {
        var note = TaskBoard.Shared([new ChoreRow("b", "Wash the car", "45 min", "Done", false, true)]).Single();

        Assert.True(note.Done);
        Assert.Equal("Done · 45 min", note.Line);
    }
}
