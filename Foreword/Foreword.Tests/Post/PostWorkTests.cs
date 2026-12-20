using Foreword.Domain.Chores;
using Foreword.Domain.Post;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Post;

/// <summary>A message Post turned into a task or a chore (Release 2), as Foreword keeps it.</summary>
public class PostWorkTests
{
    [Fact]
    public void ATaskArrivesAsAnOnceTaskWithItsDayBandAndMinutes()
    {
        var work = PostWork.Read("abcd1234abcd1234", "task", "Pick up the cake", "2026-12-25", "day", 20);

        var task = Assert.IsType<ForewordTask>(PostWork.TaskFor(work!));

        Assert.Equal("post-abcd1234abcd1234", task.Id);
        Assert.Equal(TaskKind.Once, task.Kind);
        Assert.Equal("Pick up the cake", task.Title);
        Assert.Equal(new DateOnly(2026, 12, 25), task.Due);
        Assert.Equal(TaskBand.DuringTheDay, task.When);
        Assert.Equal(20, task.Minutes);
        Assert.Equal("Pick up the cake", task.Written);
    }

    [Fact]
    public void AChoreArrivesOnTheSharedListForNobodyYet()
    {
        var work = PostWork.Read("abcd1234abcd1234", "chore", "Clear the gutters", null, null, 45);

        SharedChore chore = PostWork.ChoreFor(work!);

        Assert.Equal("post-abcd1234abcd1234", chore.Id);
        Assert.Null(chore.AssigneeId);
        Assert.Equal(45, chore.Task.Minutes);
    }

    [Theory]
    [InlineData(null, "task", "x", null, null)]
    [InlineData("id", "event", "x", null, null)]
    [InlineData("id", "task", " ", null, null)]
    [InlineData("id", "task", "x", "tomorrow", null)]
    [InlineData("id", "task", "x", null, "noon")]
    public void APartThatWontReadDropsTheWholeThing(string? id, string kind, string title, string? day, string? band) =>
        Assert.Null(PostWork.Read(id, kind, title, day, band, null));

    [Fact]
    public void MinutesOutsideTheRangeAreLeftForForewordToGuess() =>
        Assert.Null(PostWork.Read("id", "task", "x", null, null, 900)!.Minutes);
}
