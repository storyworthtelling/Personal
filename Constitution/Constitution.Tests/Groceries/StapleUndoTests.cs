using Constitution.Domain.Groceries;
using Constitution.Domain.Notices;
using static Constitution.Tests.Groceries.GroceryData;

namespace Constitution.Tests.Groceries;

public class StapleUndoTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);
    private readonly NoticeBoard board = new();
    private readonly StapleUndo undo = new();

    [Fact]
    public void ARemovedStapleIsHandedBackOnce()
    {
        var milk = Out("milk", Aisle.DairyAndEggs);
        undo.Removed(board, milk, Now);

        var act = undo.Reverse(board.TurnUndo(Now.AddSeconds(1))!);

        Assert.Equal(milk, act!.PutBack);
        Assert.Null(undo.Reverse(StapleUndo.ActKey));
    }

    [Fact]
    public void TheTicksASentListClearedAreHandedBack()
    {
        undo.Cleared(board, ["milk", "butter"], Now);

        Assert.Equal(["milk", "butter"], undo.Reverse(board.TurnUndo(Now.AddSeconds(1))!)!.TickAgain);
    }

    [Fact]
    public void NoTicksClearedFoldsNothing()
    {
        undo.Cleared(board, [], Now);

        Assert.Null(board.Fold(Now));
    }

    [Fact]
    public void TheWindowClosesAndSomeoneElsesActIsNotOurs()
    {
        undo.Removed(board, Out("milk", Aisle.DairyAndEggs), Now);

        Assert.Null(undo.Reverse("recipe-typed:discard"));
        Assert.False(undo.Expire(Now));
        Assert.True(undo.Expire(Now + NoticeBoard.UndoWindow));
        Assert.Null(undo.Reverse(StapleUndo.ActKey));
    }
}
