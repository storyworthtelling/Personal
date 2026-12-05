using Constitution.Domain.Delivery;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Infrastructure.Meals;

namespace Constitution.Tests.Delivery;

/// <summary>What Deliver now says about the meal side: the sheet's fate in words, never a bare "planned".</summary>
public class MealDeliverNoteTests
{
    private static MealPassResult Result(MealPassStep<MealWeekOutcome> plan) =>
        new(plan, new MealPassStep<MealDeadlineOutcome>.Skipped(), new MealPassStep<MealRecipesOutcome>.Skipped(), null);

    private static MealDocumentOutcome Doc(MealDocumentVerdict verdict) =>
        new("Meals", DeliveryKind.Workout, "Sam", new DateOnly(2026, 11, 29), verdict);

    [Fact]
    public void APlanThatWasNotDueIsSaidSoAndIsNotAProblem()
    {
        var note = MealDeliverNote.Describe(Result(new MealPassStep<MealWeekOutcome>.Skipped()));

        Assert.Equal(("The meal plan wasn’t due on this pass. It runs on its own schedule.", false), note);
    }

    [Fact]
    public void ABusyGateIsSaidAsItsOwnSentence()
    {
        var note = MealDeliverNote.Describe(Result(new MealPassStep<MealWeekOutcome>.Busy("Another run is using the calendars.")));

        Assert.Equal(("Another run is using the calendars.", false), note);
    }

    [Fact]
    public void AMealWeekThatWasNotPlannedSaysWhyAndIsAProblem()
    {
        var plan = new MealPassStep<MealWeekOutcome>.Done(new MealWeekOutcome.NotPlanned(MealNotPlannedBecause.BoxTooSmall, "The recipe box holds fewer than ten cards"));

        var (text, problem) = MealDeliverNote.Describe(Result(plan))!.Value;

        Assert.Equal("The meal week wasn’t planned. The recipe box holds fewer than ten cards.", text);
        Assert.True(problem);
    }

    [Fact]
    public void BeingThePartnersPhoneIsNotAProblem()
    {
        var plan = new MealPassStep<MealWeekOutcome>.Done(new MealWeekOutcome.NotPlanned(MealNotPlannedBecause.NotThePlanner, "The other phone plans this week."));

        var (text, problem) = MealDeliverNote.Describe(Result(plan))!.Value;

        Assert.Equal("The meal week wasn’t planned. The other phone plans this week.", text);
        Assert.False(problem);
    }

    [Fact]
    public void ASheetTheTabletTookIsSaidToBeWaitingForYesMarks()
    {
        var note = MealDeliverNote.Describe(Result(Planned(new MealDocumentsResult.Done([Doc(MealDocumentVerdict.Delivered)], null, 0))));

        Assert.Equal(("The meal week is planned and its sheet is on the tablet, waiting for your YES marks.", false), note);
    }

    [Fact]
    public void ASheetAlreadyOnTheTabletIsSaidSo()
    {
        var note = MealDeliverNote.Describe(Result(Planned(new MealDocumentsResult.Done([Doc(MealDocumentVerdict.Unchanged)], null, 0))));

        Assert.Equal(("The meal week is planned and its sheet is already on the tablet.", false), note);
    }

    [Fact]
    public void APageThatDidNotReachTheTabletIsAProblem()
    {
        var note = MealDeliverNote.Describe(Result(Planned(new MealDocumentsResult.Done([Doc(MealDocumentVerdict.NotDelivered), Doc(MealDocumentVerdict.Delivered)], null, 0))));

        Assert.Equal(("The meal week is planned, but 1 page didn’t reach the tablet. It tries again at the next run.", true), note);
    }

    [Fact]
    public void APageThatDidNotReachTheTabletSaysWhyWhenTheHeadCanDescribeTheFailure()
    {
        var failed = new MealDocumentOutcome("Meals", DeliveryKind.Workout, "Sam", new DateOnly(2026, 11, 29), MealDocumentVerdict.NotDelivered, new HttpRequestException("401"));

        var note = MealDeliverNote.Describe(Result(Planned(new MealDocumentsResult.Done([failed], null, 0))), _ => "reMarkable rejected the key.");

        Assert.Equal(("The meal week is planned, but 1 page didn’t reach the tablet: reMarkable rejected the key. It tries again at the next run.", true), note);
    }

    [Fact]
    public void ADocumentsStopIsAProblemWithItsOwnSentence()
    {
        var note = MealDeliverNote.Describe(Result(Planned(new MealDocumentsResult.Stopped(MealDocumentsStoppedBecause.NoTablet, "No adult has this phone’s tablet"))));

        Assert.Equal(("The meal week is planned, but no page was sent. No adult has this phone’s tablet.", true), note);
    }

    [Fact]
    public void APlanWithNoMeansToDeliverSaysNothingWasSent()
    {
        var note = MealDeliverNote.Describe(Result(Planned(null)));

        Assert.Equal(("The meal week is planned, but no page was sent.", true), note);
    }

    private static MealPassStep<MealWeekOutcome> Planned(MealDocumentsResult? documents)
    {
        var report = (MealWeekReport)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(MealWeekReport));
        return new MealPassStep<MealWeekOutcome>.Done(new MealWeekOutcome.Planned(report with { Documents = documents }));
    }
}
