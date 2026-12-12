using Foreword.Domain.Document;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.ReadBack;

public class ChecklistTicksTests
{
    private static readonly DateOnly Day = new(2026, 6, 1);

    private static ForewordTask Task(string id, string title, TaskKind kind = TaskKind.Once) =>
        new() { Id = id, Title = title, Kind = kind };

    private static readonly ChecklistShown Page = ChecklistShown.From(
        Day,
        [new PrintedTask(Task("t1", "Call the plumber"), ""), new PrintedTask(Task("t2", "Vitamins", TaskKind.Rule), "")],
        [new PrintedTask(Task("c1", "Empty the dishwasher"), "")]);

    [Fact]
    public void ThePageRemembersEveryLineItPrintedInOrderAndWhichAreChores()
    {
        Assert.Equal(["t1", "t2", "c1"], Page.Lines.Select(line => line.Id));
        Assert.Equal([false, false, true], Page.Lines.Select(line => line.Chore));
    }

    [Fact]
    public void TheQuestionNumbersEveryPrintedLine()
    {
        var question = ChecklistTicks.Question(Page);

        Assert.Contains("1. Call the plumber", question);
        Assert.Contains("2. Vitamins", question);
        Assert.Contains("3. Empty the dishwasher", question);
    }

    [Fact]
    public void ATickedNumberIsTheLinePrintedThere()
    {
        var ticked = ChecklistTicks.Parse("""{"checked":[1,3]}""", Page);

        Assert.Equal(["t1", "c1"], ticked.Select(line => line.Id));
    }

    [Theory]
    [InlineData("""{"checked":[0,4,2,2,"1"]}""")]
    [InlineData("not json at all")]
    [InlineData("""{"marked":[1]}""")]
    public void ANumberNeverPrintedARepeatOrAnotherShapeTicksNothingMore(string reply)
    {
        var ticked = ChecklistTicks.Parse(reply, Page);

        Assert.True(ticked.Count <= 1);
        Assert.All(ticked, line => Assert.Equal("t2", line.Id));
    }

    [Fact]
    public void ATickedOnceTaskIsDoneOnTheDayOfItsPage()
    {
        var done = TaskTicks.Close(Task("t1", "Call the plumber"), Day);

        Assert.Equal(Day, done!.DoneOn);
    }

    [Theory]
    [InlineData(TaskKind.Rule)]
    [InlineData(TaskKind.Smart)]
    public void ATickedRepeatingTaskHasNothingToClose(TaskKind kind) =>
        Assert.Null(TaskTicks.Close(Task("t2", "Vitamins", kind), Day));

    [Fact]
    public void AOnceTaskTickedOffNoLongerPrints()
    {
        var done = Task("t1", "Call the plumber") with { DoneOn = Day };

        var printed = TaskPlacement.ForToday([done], Day.AddDays(1), _ => 0, AwayPause.None);

        Assert.Empty(printed);
    }
}
