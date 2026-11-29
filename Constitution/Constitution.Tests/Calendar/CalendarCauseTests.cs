using System.Net;
using Constitution.Domain.Calendar;
using Constitution.Domain.Diagnostics;
using Constitution.Domain.Workouts.Pipeline;
using Constitution.Infrastructure.Calendar;

namespace Constitution.Tests.Calendar;

/// <summary>
/// A week not planned because a calendar could not be read said only "calendars unreadable" in the trail, so the log loop could not tell a
/// calendar nobody set up from one Google refused. Each unreadable calendar now names which calendar and why, in the trail's fixed words.
/// </summary>
public class CalendarCauseTests
{
    [Theory]
    [InlineData(GoogleHouseholdCalendars.OwnNotSet, CalendarCause.NotSet)]
    [InlineData(GoogleHouseholdCalendars.FamilyNotSet, CalendarCause.NotSet)]
    [InlineData(GoogleHouseholdCalendars.ChildrenNotSet, CalendarCause.NotSet)]
    [InlineData(GoogleHouseholdCalendars.TooManyEvents, CalendarCause.TooManyEvents)]
    [InlineData("A calendar couldn’t be reached.", CalendarCause.Unreachable)]
    [InlineData("A calendar didn’t answer in time.", CalendarCause.TimedOut)]
    [InlineData("Something nobody wrote a class for.", CalendarCause.Unknown)]
    public void AKnownSentenceNamesItsCause(string reason, CalendarCause expected) =>
        Assert.Equal(expected, CalendarCauses.Of(reason));

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, CalendarCause.SignInRejected)]
    [InlineData(HttpStatusCode.Forbidden, CalendarCause.AccessRefused)]
    [InlineData(HttpStatusCode.NotFound, CalendarCause.NotFound)]
    [InlineData(HttpStatusCode.Gone, CalendarCause.Gone)]
    [InlineData(HttpStatusCode.TooManyRequests, CalendarCause.RateLimited)]
    [InlineData(HttpStatusCode.ServiceUnavailable, CalendarCause.Unreachable)]
    public void EveryStatusSentenceCalendarErrorsWritesNamesItsCause(HttpStatusCode status, CalendarCause expected) =>
        Assert.Equal(expected, CalendarCauses.Of(CalendarErrors.Reason(status)));

    [Theory]
    [InlineData(CalendarSource.Family, CalendarCause.NotSet, "workout week family calendar unreadable, not set")]
    [InlineData(CalendarSource.Own, CalendarCause.SignInRejected, "workout week own calendar unreadable, sign-in rejected")]
    [InlineData(CalendarSource.Children, CalendarCause.AccessRefused, "workout week children calendar unreadable, access refused")]
    [InlineData(CalendarSource.Own, CalendarCause.Unknown, "workout week own calendar unreadable, reason unknown")]
    public void TheTrailNamesTheCalendarAndTheCause(CalendarSource source, CalendarCause cause, string expected) =>
        Assert.Equal(expected, WorkoutWeekTrail.CalendarCausePhrase(source, cause));

    [Fact]
    public void EveryCauseHasAPhraseThatIsAProblemAndInTheVocabulary()
    {
        foreach (var source in Enum.GetValues<CalendarSource>())
        {
            foreach (var cause in Enum.GetValues<CalendarCause>())
            {
                var phrase = WorkoutWeekTrail.CalendarCausePhrase(source, cause);
                Assert.True(TrailLevel.IsProblem(phrase), phrase);
                foreach (var word in System.Text.RegularExpressions.Regex.Matches(phrase, "[A-Za-z]+").Select(match => match.Value))
                {
                    Assert.Contains(word, TrailLines.Vocabulary);
                }
            }
        }
    }
}
