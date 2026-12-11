using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// Which of the checklist's three time bands a task belongs in, inferred rather than set by hand
/// (Q63). Nobody is going to tag every task with a time of day, and a list that all lands in one
/// band is the single column the three-band layout exists to avoid.
/// </summary>
public class TaskBandsTests
{
    private static readonly DateOnly Today = new(2026, 9, 13);

    private static ForewordTask Task(string title, TaskKind kind = TaskKind.Once) =>
        new() { Id = title, Title = title, Kind = kind };

    [Fact]
    public void MostThingsHappenDuringTheDay()
    {
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.For(Task("Call Mom")));
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.For(Task("Order Riley’s cleats")));
    }

    [Fact]
    public void SomeThingsAreObviouslyMorning()
    {
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("Vitamins")));
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("Read the brief")));
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("Breakfast with Dana")));
    }

    [Fact]
    public void SomeThingsAreObviouslyEvening()
    {
        Assert.Equal(TaskBand.Evening, TaskBands.For(Task("Bins out")));
        Assert.Equal(TaskBand.Evening, TaskBands.For(Task("Sign Riley’s permission slip tonight")));
    }

    [Fact]
    public void TheWordCanBeAnywhereInTheTitleAndAnyCase()
    {
        Assert.Equal(TaskBand.Evening, TaskBands.For(Task("Put the BINS out")));
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("take vitamins")));
    }

    /// <summary>
    /// A word inside another word is not the word. "Morning" matching inside a title is fine;
    /// "bin" matching inside "binder" or "combine" is how a keyword rule quietly files half the
    /// list under Evening.
    /// </summary>
    [Fact]
    public void AWordInsideAnotherWordDoesNotCount()
    {
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.For(Task("Combine the two drafts")));
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.For(Task("Order a new binder")));
    }

    [Fact]
    public void TheHeadingsAreTheWordsInTheMockup()
    {
        Assert.Equal("Morning", TaskBands.Heading(TaskBand.Morning));
        Assert.Equal("During the day", TaskBands.Heading(TaskBand.DuringTheDay));
        Assert.Equal("Evening", TaskBands.Heading(TaskBand.Evening));
    }

    /// <summary>
    /// The marker says how the task behaves rather than where it came from. Origin is not the
    /// interesting thing about a task on a page — what it will do next morning is.
    /// </summary>
    [Fact]
    public void TheKindIsTheBehaviour()
    {
        Assert.Equal("rule", TaskBands.Kind(Task("Vitamins", TaskKind.Rule)));
        Assert.Equal("smart", TaskBands.Kind(Task("Mow the lawn", TaskKind.Smart)));
        Assert.Equal("once", TaskBands.Kind(Task("Call Mom")));
    }

    // ---- the owner's own choice, and the shape of the day (Phase 0) ----

    [Fact]
    public void ATasksOwnChoiceBeatsTheKeywords()
    {
        // "Bins out" would be Evening by its words; the owner put it in the middle of the day.
        var task = Task("Bins out") with { When = TaskBand.DuringTheDay };
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.For(task));

        Assert.Equal(TaskBand.Evening, TaskBands.For(Task("Call Mom") with { When = TaskBand.Evening }));
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("Call Mom") with { When = TaskBand.Morning }));
    }

    [Fact]
    public void NoChoiceFallsBackToTheKeywords()
    {
        Assert.Equal(TaskBand.Morning, TaskBands.For(Task("Vitamins") with { When = null }));
    }

    /// <summary>A repeating task keeps its usual band whatever day it falls on, weekends included.</summary>
    [Fact]
    public void ARepeatingTaskKeepsItsBandOnAnyDay()
    {
        var rule = Task("Call the school", TaskKind.Rule) with { When = TaskBand.Morning };

        Assert.Equal(TaskBand.Morning, TaskBands.For(rule));
    }

    private static readonly DayShape Shape = new(new TimeOnly(8, 0), new TimeOnly(20, 0));

    [Theory]
    [InlineData(6, 30, TaskBand.Morning)]
    [InlineData(7, 59, TaskBand.Morning)]
    [InlineData(8, 0, TaskBand.DuringTheDay)]
    [InlineData(12, 0, TaskBand.DuringTheDay)]
    [InlineData(19, 59, TaskBand.DuringTheDay)]
    [InlineData(20, 0, TaskBand.Evening)]
    [InlineData(21, 30, TaskBand.Evening)]
    public void ATimeFallsBeforeWorkDuringTheDayOrAfterBedtime(int hour, int minute, TaskBand expected)
    {
        Assert.Equal(expected, TaskBands.ForTime(new TimeOnly(hour, minute), Shape));
    }

    [Fact]
    public void WithoutWorkHoursNothingIsBeforeWork()
    {
        var shape = new DayShape(null, new TimeOnly(20, 0));

        Assert.Equal(TaskBand.DuringTheDay, TaskBands.ForTime(new TimeOnly(6, 0), shape));
        Assert.Equal(TaskBand.Evening, TaskBands.ForTime(new TimeOnly(21, 0), shape));
    }

    [Fact]
    public void WithoutABedtimeNothingIsAfterIt()
    {
        var shape = new DayShape(new TimeOnly(8, 0), null);

        Assert.Equal(TaskBand.Morning, TaskBands.ForTime(new TimeOnly(7, 0), shape));
        Assert.Equal(TaskBand.DuringTheDay, TaskBands.ForTime(new TimeOnly(22, 0), shape));
    }
}
