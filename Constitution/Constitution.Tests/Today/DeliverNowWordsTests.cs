using Constitution.Domain.Calendar;
using Constitution.Domain.Today;
using Constitution.Domain.Workouts.Pipeline;

namespace Constitution.Tests.Today;

/// <summary>
/// Today's Deliver now button and the line it leaves on the page. The words are fixed copy: a sentence in sentence case, with a full stop,
/// no digits (a count would travel through Quantities) and no "please".
/// </summary>
public class DeliverNowWordsTests
{
    [Fact]
    public void TheButtonIsLabelledDeliverNow()
    {
        Assert.Equal("Deliver now", DeliverNowWords.Label);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheLineIsASentenceInSentenceCase(bool planned)
    {
        var line = DeliverNowWords.Line(planned);

        Assert.True(char.IsUpper(line[0]), line);
        Assert.EndsWith(".", line);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoLineCarriesADigitOrPlease(bool planned)
    {
        var line = DeliverNowWords.Line(planned);

        Assert.DoesNotContain(line, character => char.IsDigit(character));
        Assert.DoesNotContain("please", line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ThePlannedLineSaysTheWeekWasSent()
    {
        Assert.Equal("The week is planned and sent to the tablet.", DeliverNowWords.Line(planned: true));
    }

    [Fact]
    public void TheNotPlannedLinePointsAtTheWaitingPage()
    {
        Assert.Equal("The week wasn’t planned. The Waiting page says why.", DeliverNowWords.Line(planned: false));
    }

    private static DocumentOutcome Doc(DocumentVerdict verdict) =>
        new("Workout", "Sam", new DateOnly(2026, 11, 30), verdict);

    [Fact]
    public void APlannedWeekWithAPageTheTabletTookSaysItWasSent()
    {
        var (text, problem) = DeliverNowWords.Line([Doc(DocumentVerdict.Delivered), Doc(DocumentVerdict.Unchanged)]);

        Assert.Equal("The week is planned and sent to the tablet.", text);
        Assert.False(problem);
    }

    [Fact]
    public void APlannedWeekThatSentNothingDoesNotSayItSentAnything()
    {
        var (text, problem) = DeliverNowWords.Line(
            [Doc(DocumentVerdict.Unchanged), Doc(DocumentVerdict.Unchanged), Doc(DocumentVerdict.NotOnCalendar), Doc(DocumentVerdict.TooLate), Doc(DocumentVerdict.Withdrawn)]);

        Assert.Equal(
            "The week is planned. No new pages went to the tablet: 2 already recorded as sent, 1 past their start, 1 not on the calendar, 1 taken off.",
            text);
        Assert.False(problem);

        Assert.Equal(
            "The week is planned. No page was made because there is no session today.",
            DeliverNowWords.Line([], deliversFor: 1).Text);
    }

    [Fact]
    public void WithNoOneToDeliverForTheLineSaysToChooseWhoThisPhoneDeliversFor()
    {
        var (text, problem) = DeliverNowWords.Line([], deliversFor: 0);

        Assert.Equal("The week is planned, but this phone isn’t set to deliver for anyone. Choose who in Settings, under Household.", text);
        Assert.True(problem);
    }

    [Fact]
    public void APageLeftAloneOnTheTabletIsSaid()
    {
        var (text, problem) = DeliverNowWords.Line([Doc(DocumentVerdict.Kept)]);

        Assert.Equal("The week is planned. A page already on the tablet was left as it is.", text);
        Assert.False(problem);
    }

    [Fact]
    public void APageThatDidNotReachTheTabletIsAProblemEvenWhenAnotherDid()
    {
        var (text, problem) = DeliverNowWords.Line([Doc(DocumentVerdict.Delivered), Doc(DocumentVerdict.NotDelivered), Doc(DocumentVerdict.NotBuilt)]);

        Assert.Equal("The week is planned, but 2 pages didn’t reach the tablet. It tries again at the next run.", text);
        Assert.True(problem);
    }

    [Fact]
    public void APageThatDidNotReachTheTabletSaysWhyWhenTheHeadCanDescribeTheFailure()
    {
        var documents = new[]
        {
            new DocumentOutcome("Workout", "Sam", new DateOnly(2026, 11, 30), DocumentVerdict.NotDelivered, new HttpRequestException("401")),
            new DocumentOutcome("Workout", "Sam", new DateOnly(2026, 12, 1), DocumentVerdict.NotDelivered, new HttpRequestException("401")),
            new DocumentOutcome("Workout", "Sam", new DateOnly(2026, 12, 2), DocumentVerdict.NotDelivered, new TimeoutException()),
        };

        var (text, problem) = DeliverNowWords.Line(documents, 1, failure => failure is HttpRequestException ? "reMarkable rejected the key." : "It took too long.");

        Assert.Equal(
            "The week is planned, but 3 pages didn’t reach the tablet: reMarkable rejected the key; It took too long. It tries again at the next run.",
            text);
        Assert.True(problem);
    }

    [Fact]
    public void OnePageThatDidNotReachTheTabletAgreesWithItsNoun()
    {
        var (text, _) = DeliverNowWords.Line([Doc(DocumentVerdict.NotDelivered)]);

        Assert.Equal("The week is planned, but 1 page didn’t reach the tablet. It tries again at the next run.", text);
    }

    private static WorkoutWeekReport ReportWith(
        IReadOnlyList<DocumentOutcome> documents, IReadOnlyList<string> deliveredFor, IReadOnlyList<PersonCalendarProblem> problems)
    {
        var report = (WorkoutWeekReport)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(WorkoutWeekReport));
        return report with { Documents = documents, DeliveredFor = deliveredFor, CalendarProblems = problems };
    }

    [Fact]
    public void ACalendarThatCouldNotBeReadForThisPhonesAdultIsSaidNotHiddenBehindNoSessionToday()
    {
        var report = ReportWith(
            [],
            ["Sam"],
            [new PersonCalendarProblem("Sam", new UnreadableCalendar(CalendarSource.Own, "This person’s calendar isn’t set."))]);

        var (text, problem) = DeliverNowWords.Line(report);

        Assert.Equal("The week is planned, but a calendar couldn’t be read, so no sessions were made for you. This person’s calendar isn’t set.", text);
        Assert.True(problem);
    }

    [Fact]
    public void AnotherAdultsUnreadableCalendarIsAddedToWhateverTheLineAlreadySays()
    {
        var report = ReportWith(
            [Doc(DocumentVerdict.Delivered)],
            ["Sam"],
            [new PersonCalendarProblem("Lee", new UnreadableCalendar(CalendarSource.Own, "Google refused access to a calendar; it may not be shared."))]);

        var (text, problem) = DeliverNowWords.Line(report);

        Assert.Equal(
            "The week is planned and sent to the tablet. A calendar couldn’t be read for someone else in the household. Google refused access to a calendar; it may not be shared.",
            text);
        Assert.True(problem);
    }

    [Fact]
    public void WithNoCalendarProblemsTheReportReadsAsTheDocumentsDo()
    {
        var report = ReportWith([], ["Sam"], []);

        Assert.Equal(DeliverNowWords.Line([], deliversFor: 1), DeliverNowWords.Line(report));
    }

    [Fact]
    public void AWeekNotPlannedSaysWhyInTheRunsOwnWordsAndNamesEachCalendarProblemOnce()
    {
        var outcome = new WorkoutWeekOutcome.NotPlanned(
            NotPlannedBecause.CalendarsUnreadable,
            [
                new UnreadableCalendar(CalendarSource.Family, "The family calendar isn’t set."),
                new UnreadableCalendar(CalendarSource.Own, "This person’s calendar isn’t set."),
                new UnreadableCalendar(CalendarSource.Own, "This person’s calendar isn’t set."),
            ],
            "No adult’s calendars could be read in full, so nobody’s free time is known.");

        var (text, problem) = DeliverNowWords.Line(outcome);

        Assert.Equal(
            "The week wasn’t planned. No adult’s calendars could be read in full, so nobody’s free time is known. The family calendar isn’t set. This person’s calendar isn’t set.",
            text);
        Assert.True(problem);
    }

    [Fact]
    public void AWeekNotPlannedWithNoCalendarProblemsSaysJustItsReason()
    {
        var (text, problem) = DeliverNowWords.Line(new WorkoutWeekOutcome.NotPlanned(NotPlannedBecause.NoOneToPlan, [], "The rules name no adult to plan for."));

        Assert.Equal("The week wasn’t planned. The rules name no adult to plan for.", text);
        Assert.True(problem);
    }

    [Fact]
    public void WorkingIsAStatusSentenceNotASpinner()
    {
        Assert.Equal("Delivering the week…", DeliverNowWords.Working);
    }
}
