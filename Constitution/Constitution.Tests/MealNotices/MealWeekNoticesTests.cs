using Constitution.Domain.Meals;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Domain.Notices;
using Constitution.Domain.Waiting;
using Constitution.Domain.Workouts;
using Constitution.Domain.Workouts.Pipeline;
using Constitution.Tests.Calendar;
using Constitution.Tests.MealWeekDocuments;
using Storyworthtelling.Folds;

namespace Constitution.Tests.MealNotices;

/// <summary>
/// Phase 2, release 1: the meal run used to say nothing when it could not plan, so the week plan simply never appeared. Each run now states
/// what it found behind the dog-ear: a box short of ten cards is the box's own notice, any other reason the household can mend is the week's,
/// naming which, and a run that plans takes both away. Not being the planner is no trouble at all.
/// </summary>
public class MealWeekNoticesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 4, 11, 0, 0, TimeSpan.Zero);

    private static MealWeekOutcome NotPlanned(MealNotPlannedBecause because) => new MealWeekOutcome.NotPlanned(because, "A plain sentence.");

    private static MealWeekOutcome Planned(MealWeek week) =>
        new MealWeekOutcome.Planned(new MealWeekReport(week, PlanOrigin.RulesOnly, null, [], null, false, MealRecordSave.Saved, false));

    [Theory]
    [InlineData(MealNotPlannedBecause.NotConfigured)]
    [InlineData(MealNotPlannedBecause.NoOneToPlan)]
    [InlineData(MealNotPlannedBecause.RecipesUnavailable)]
    [InlineData(MealNotPlannedBecause.HistoryUnreadable)]
    [InlineData(MealNotPlannedBecause.TasteUnreadable)]
    [InlineData(MealNotPlannedBecause.CalendarsUnreadable)]
    public void AReasonTheHouseholdCanMendRaisesTheWeekNotice(MealNotPlannedBecause because)
    {
        var board = new NoticeBoard();

        Assert.True(MealWeekNotices.Apply(board, NotPlanned(because), Now));

        var waiting = Assert.Single(board.Waiting());
        Assert.Equal(NoticeKind.WeekNotPlanned, waiting.Kind);
        Assert.Equal(FoldRole.Problem, waiting.Role);
        Assert.StartsWith(MealNotPlannedCause.Prefix, waiting.CauseKey, StringComparison.Ordinal);
        Assert.NotEqual(WorkoutWeekNotices.NotPlannedCause, waiting.CauseKey);
    }

    [Fact]
    public void ABoxShortOfTenRaisesTheBoxNoticeNotTheWeekOne()
    {
        var board = new NoticeBoard();

        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.BoxTooSmall), Now);

        var waiting = Assert.Single(board.Waiting());
        Assert.Equal(NoticeKind.BoxUnderTen, waiting.Kind);
        Assert.Equal(MealWeekNotices.BoxUnderTenCause, waiting.CauseKey);
    }

    [Fact]
    public void AKeptWeekStoppedForTheBoxRaisesTheBoxNotice()
    {
        var board = new NoticeBoard();

        MealWeekNotices.Apply(board, Planned(MealWeek.NotPlanned(InventedFamily.Sunday, MealStop.BoxTooSmall, "Too few cards.")), Now);

        Assert.Equal(NoticeKind.BoxUnderTen, Assert.Single(board.Waiting()).Kind);
    }

    [Fact]
    public void AKeptWeekStoppedForACalendarRaisesTheWeekNotice()
    {
        var board = new NoticeBoard();

        MealWeekNotices.Apply(board, Planned(MealWeek.NotPlanned(InventedFamily.Sunday, MealStop.CalendarUnreadable, "A calendar couldn’t be read.")), Now);

        var waiting = Assert.Single(board.Waiting());
        Assert.Equal(NoticeKind.WeekNotPlanned, waiting.Kind);
        Assert.Equal(MealNotPlannedCause.KeyFor(MealNotPlannedBecause.CalendarsUnreadable), waiting.CauseKey);
    }

    [Fact]
    public void ANewReasonReplacesTheOldOne()
    {
        var board = new NoticeBoard();
        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.NotConfigured), Now);

        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.CalendarsUnreadable), Now);

        Assert.Equal(MealNotPlannedCause.KeyFor(MealNotPlannedBecause.CalendarsUnreadable), Assert.Single(board.Waiting()).CauseKey);
    }

    [Fact]
    public void APlannedWeekTakesTheMealNoticesAwayAndLeavesTheWorkoutOne()
    {
        var board = new NoticeBoard();
        board.Raise(NoticeKind.WeekNotPlanned, WorkoutWeekNotices.NotPlannedCause, Now);
        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.BoxTooSmall), Now);
        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.NotConfigured), Now);

        Assert.True(MealWeekNotices.Apply(board, Planned(DocsData.Week()), Now));

        Assert.Equal(WorkoutWeekNotices.NotPlannedCause, Assert.Single(board.Waiting()).CauseKey);
    }

    [Theory]
    [InlineData(MealNotPlannedBecause.NotThePlanner)]
    [InlineData(MealNotPlannedBecause.PlanningNotReady)]
    public void NotBeingThePlannerIsNoTrouble(MealNotPlannedBecause because)
    {
        var board = new NoticeBoard();
        MealWeekNotices.Apply(board, NotPlanned(MealNotPlannedBecause.CalendarsUnreadable), Now);

        MealWeekNotices.Apply(board, NotPlanned(because), Now);

        Assert.Empty(board.Waiting());
    }

    [Fact]
    public void EveryMealReasonSaysItsOwnWordsOnTheWaitingPage()
    {
        var bodies = new HashSet<string>();
        foreach (var because in Enum.GetValues<MealNotPlannedBecause>())
        {
            if (because is MealNotPlannedBecause.NotThePlanner or MealNotPlannedBecause.PlanningNotReady or MealNotPlannedBecause.BoxTooSmall)
            {
                continue;
            }

            var board = new NoticeBoard();
            MealWeekNotices.Apply(board, NotPlanned(because), Now);
            var item = Assert.Single(WaitingPageModel.From(board, Now).Items);
            Assert.Equal(MealNotPlannedCause.Title, item.Title);
            Assert.True(bodies.Add(item.Body), because + " shares its words with another reason.");
        }
    }

    [Fact]
    public void TheWorkoutWeekKeepsItsOwnWords()
    {
        var board = new NoticeBoard();
        board.Raise(NoticeKind.WeekNotPlanned, WorkoutWeekNotices.NotPlannedCause, Now);

        var item = Assert.Single(WaitingPageModel.From(board, Now).Items);

        Assert.Equal("This week couldn’t be planned", item.Title);
    }
}
