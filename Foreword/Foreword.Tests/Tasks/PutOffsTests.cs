using Foreword.Domain.Chores;
using Foreword.Domain.Document;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// A once task printed three mornings without a check gets a calendar block (Release 2, the owner's approved mock-up):
/// in the owner's first gap of the coming day, said on the post-it and at the foot of The Day.
/// </summary>
public class PutOffsTests
{
    private static readonly DateOnly Today = new(2026, 12, 23);

    private static ForewordTask Once(int putOff = 0, DateTime? blockAt = null, int minutes = 30) => new()
    {
        Id = "t1", Title = "Call the plumber", Kind = TaskKind.Once, Minutes = minutes, PutOff = putOff, BlockAt = blockAt,
    };

    [Fact]
    public void AnUncheckedOnceTaskCountsAnotherMorning()
    {
        Assert.Equal(1, PutOffs.Counted(Once())!.PutOff);
    }

    [Fact]
    public void RepeatingTasksAndDoneTasksAreNeverCounted()
    {
        Assert.Null(PutOffs.Counted(Once() with { Kind = TaskKind.Rule }));
        Assert.Null(PutOffs.Counted(Once() with { DoneOn = Today }));
    }

    [Fact]
    public void TheThirdMorningIsDue()
    {
        Assert.False(PutOffs.Due(Once(putOff: 2), Today));
        Assert.True(PutOffs.Due(Once(putOff: 3), Today));
    }

    /// <summary>A block still to come stands (the owner may have moved it on); one whose day has passed is placed again.</summary>
    [Fact]
    public void ABlockStillToComeIsNotPlacedAgain()
    {
        Assert.False(PutOffs.Due(Once(putOff: 3, blockAt: Today.AddDays(2).ToDateTime(new TimeOnly(9, 0))), Today));
        Assert.True(PutOffs.Due(Once(putOff: 4, blockAt: Today.AddDays(-1).ToDateTime(new TimeOnly(9, 0))), Today));
    }

    [Fact]
    public void ItGoesInTheFirstGapThatHoldsIt()
    {
        var gaps = new[]
        {
            new TimeBlock(Today.ToDateTime(new TimeOnly(7, 0)), Today.ToDateTime(new TimeOnly(7, 20))),
            new TimeBlock(Today.ToDateTime(new TimeOnly(17, 15)), Today.ToDateTime(new TimeOnly(18, 0))),
        };

        var block = PutOffs.Place(gaps, 30);

        Assert.Equal(Today.ToDateTime(new TimeOnly(17, 15)), block!.Value.Start);
        Assert.Equal(Today.ToDateTime(new TimeOnly(17, 45)), block.Value.End);
    }

    [Fact]
    public void NoGapThatHoldsItPlacesNothing()
    {
        Assert.Null(PutOffs.Place([new TimeBlock(Today.ToDateTime(new TimeOnly(7, 0)), Today.ToDateTime(new TimeOnly(7, 20)))], 30));
    }

    [Fact]
    public void ThePostItSaysWhenAndHowLong()
    {
        var task = Once(putOff: 3, blockAt: Today.ToDateTime(new TimeOnly(17, 15)));

        Assert.Equal("Today 5:15 pm · put off 3 mornings", PutOffs.Line(task, Today));
        Assert.Equal("Tomorrow 5:15 pm · put off 3 mornings", PutOffs.Line(task, Today.AddDays(-1)));
        Assert.Equal("Sat 5:15 pm · put off 3 mornings", PutOffs.Line(task with { BlockAt = Today.AddDays(3).ToDateTime(new TimeOnly(17, 15)) }, Today));
    }

    [Fact]
    public void APastBlockOrNoneSaysOnlyHowLong()
    {
        Assert.Equal("Put off 3 mornings", PutOffs.Line(Once(putOff: 3), Today));
        Assert.Equal("Put off 4 mornings", PutOffs.Line(Once(putOff: 4, blockAt: Today.AddDays(-1).ToDateTime(new TimeOnly(9, 0))), Today));
        Assert.Null(PutOffs.Line(Once(putOff: 2), Today));
    }

    [Fact]
    public void TheKeyNamesTheTaskAndIsNotTaskTime()
    {
        Assert.Equal("fw-put-off:t1", PutOffs.Key("t1"));
        Assert.Equal("t1", PutOffs.TaskIdOf(PutOffs.Key("t1")));
        Assert.Null(PutOffs.TaskIdOf(TaskTimeKey.For("alex", Today, 0)));
    }

    [Fact]
    public void TheDaysFootSaysWhatWasGivenATime()
    {
        var report = ReadBackReport.Nothing.WithBlock("Call the plumber", Today.ToDateTime(new TimeOnly(17, 15)));

        Assert.Contains("Given a time on your calendar: Call the plumber at 5:15 pm", report.Lines());
    }

    [Fact]
    public void ThePostItCarriesTheBlock()
    {
        var task = Once(putOff: 3, blockAt: Today.ToDateTime(new TimeOnly(17, 15))) with { When = TaskBand.Evening };

        Assert.Equal("Today 5:15 pm · put off 3 mornings", TaskBoard.Lay([task], Today).Single().Notes.Single().Line);
    }
}
