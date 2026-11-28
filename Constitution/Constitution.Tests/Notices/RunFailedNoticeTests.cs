using Constitution.Domain.Notices;
using Storyworthtelling.Folds;

namespace Constitution.Tests.Notices;

/// <summary>
/// A weekly run that stops on a fault raises one Problem notice on the board (the dog-ear and the Waiting page), keyed by which run it was,
/// and the next run that finishes clears it. Nothing here is a count or a message: the words are fixed copy.
/// </summary>
public class RunFailedNoticeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 6, 45, 0, TimeSpan.Zero);

    [Fact]
    public void AFailedRunRaisesAProblemNoticeForItsOwnCause()
    {
        var board = new NoticeBoard();

        Assert.True(board.Raise(NoticeKind.RunFailed, RunFailureCauses.Workout, Now));

        var waiting = Assert.Single(board.Waiting());
        Assert.Equal(NoticeKind.RunFailed, waiting.Kind);
        Assert.Equal(RunFailureCauses.Workout, waiting.CauseKey);
        Assert.Equal(FoldRole.Problem, waiting.Role);
    }

    [Fact]
    public void TheSameFailureTwiceIsOneNotice()
    {
        var board = new NoticeBoard();
        board.Raise(NoticeKind.RunFailed, RunFailureCauses.Meals, Now);

        Assert.False(board.Raise(NoticeKind.RunFailed, RunFailureCauses.Meals, Now.AddHours(1)));
        Assert.Single(board.Waiting());
    }

    [Fact]
    public void EachRunKeepsItsOwnNotice()
    {
        var board = new NoticeBoard();
        board.Raise(NoticeKind.RunFailed, RunFailureCauses.Workout, Now);
        board.Raise(NoticeKind.RunFailed, RunFailureCauses.Meals, Now);

        Assert.Equal(2, board.Waiting().Count);
        Assert.True(board.Resolve(RunFailureCauses.Workout));
        Assert.Equal(RunFailureCauses.Meals, Assert.Single(board.Waiting()).CauseKey);
    }

    [Fact]
    public void TheCausesAreDistinctAndNamed()
    {
        Assert.NotEqual(RunFailureCauses.Workout, RunFailureCauses.Meals);
        Assert.StartsWith("run:", RunFailureCauses.Workout);
        Assert.StartsWith("run:", RunFailureCauses.Meals);
    }
}
