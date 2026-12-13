using Constitution.Domain.Groceries;
using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Screens;
using Constitution.Domain.Notices;
using Constitution.Domain.Recipes;
using Constitution.Domain.Waiting;
using Constitution.Tests.Calendar;
using Constitution.Tests.MealWeekDocuments;

namespace Constitution.Tests.MealNotices;

/// <summary>
/// Phase 2, release 1 (D90, never raised until now): once a week is planned and its list has not gone to Keep, "This week’s groceries are ready"
/// waits behind the dog-ear with its one Send to Keep button. Nothing is offered before the plan exists, nor for a week the planner stopped,
/// and the notice goes once that week's list has been sent.
/// </summary>
public class KeepHandoffTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 25, 15, 0, 0, TimeSpan.Zero);

    private static MealWeekScreenRead Ready(MealWeek week) =>
        new MealWeekScreenRead.Ready(new MealWeekSnapshot(week, new Dictionary<RecipeId, DishFacts>()));

    [Fact]
    public void APlannedWeekWhoseListHasNotGoneRaisesTheHandoff()
    {
        var board = new NoticeBoard();

        Assert.True(KeepHandoff.State(board, Ready(DocsData.Week()), sentWeek: null, Now));

        var waiting = Assert.Single(board.Waiting());
        Assert.Equal(NoticeKind.KeepHandoff, waiting.Kind);
        Assert.Equal(KeepHandoff.CauseFor(InventedFamily.Sunday), waiting.CauseKey);
        Assert.Equal(WaitingActionId.SendToKeep, Assert.Single(WaitingPageModel.From(board, Now).Items).Button!.Action);
    }

    [Fact]
    public void ThatWeeksListSentTakesItAway()
    {
        var board = new NoticeBoard();
        KeepHandoff.State(board, Ready(DocsData.Week()), null, Now);

        KeepHandoff.State(board, Ready(DocsData.Week()), InventedFamily.Sunday, Now);

        Assert.Empty(board.Waiting());
    }

    [Fact]
    public void LastWeeksListSentStillOffersThisOne()
    {
        var board = new NoticeBoard();

        KeepHandoff.State(board, Ready(DocsData.Week()), InventedFamily.Sunday.AddDays(-7), Now);

        Assert.Equal(NoticeKind.KeepHandoff, Assert.Single(board.Waiting()).Kind);
    }

    [Fact]
    public void NothingIsOfferedBeforeThePlanExists()
    {
        var board = new NoticeBoard();
        KeepHandoff.State(board, Ready(DocsData.Week()), null, Now);

        KeepHandoff.State(board, new MealWeekScreenRead.NoPlanYet(), null, Now);

        Assert.Empty(board.Waiting());
    }

    [Fact]
    public void NothingIsOfferedForAWeekThePlannerStopped()
    {
        var board = new NoticeBoard();

        KeepHandoff.State(board, Ready(MealWeek.NotPlanned(InventedFamily.Sunday, MealStop.BoxTooSmall, "Too few cards.")), null, Now);

        Assert.Empty(board.Waiting());
    }

    [Fact]
    public void AWeekThatCannotBeReadLeavesTheBoardAlone()
    {
        var board = new NoticeBoard();
        KeepHandoff.State(board, Ready(DocsData.Week()), null, Now);

        Assert.False(KeepHandoff.State(board, new MealWeekScreenRead.Unavailable("The saved weeks can’t be read."), null, Now));

        Assert.Single(board.Waiting());
    }

    [Fact]
    public void ANewWeekReplacesLastWeeksOffer()
    {
        var board = new NoticeBoard();
        var last = MealWeek.Planned(InventedFamily.Sunday.AddDays(-7), Enumerable.Range(0, 7).Select(offset => DinnerChoice.EatOut(InventedFamily.Sunday.AddDays(offset - 7), "Out all week.")));
        KeepHandoff.State(board, Ready(last), null, Now);

        KeepHandoff.State(board, Ready(DocsData.Week()), null, Now);

        Assert.Equal(KeepHandoff.CauseFor(InventedFamily.Sunday), Assert.Single(board.Waiting()).CauseKey);
    }

    [Fact]
    public void TheSentWeekRoundTrips()
    {
        Assert.Equal(InventedFamily.Sunday, KeepSentCodec.Decode(KeepSentCodec.Encode(InventedFamily.Sunday)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a date")]
    public void ASentRecordThatWillNotReadIsNoneSent(string? text)
    {
        Assert.Null(KeepSentCodec.Decode(text));
    }
}
