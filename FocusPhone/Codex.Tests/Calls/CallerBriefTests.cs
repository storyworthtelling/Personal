using Codex.Domain.Calls;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Calls;

/// <summary>
/// Phase 2, release 1 (the owner's approved round four): the answer screen shows the caller's week of correspondence as a
/// short summary, filed messages included, and the exact words of anything they sent in the last hour.
/// </summary>
public class CallerBriefTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 13, 18, 0, 0, TimeSpan.Zero);

    private static CallerMessage Text(double minutesAgo, string words, bool incoming = true, bool filed = false) =>
        new(TimelineItemKind.Message, incoming, Now.AddMinutes(-minutesAgo), null, words, filed);

    private static CallerMessage Mail(double minutesAgo, string subject, string body, bool filed = false) =>
        new(TimelineItemKind.Email, true, Now.AddMinutes(-minutesAgo), subject, body, filed);

    [Fact]
    public void TheWeekIsSevenDaysOldestFirstWithFiledMessagesIncluded()
    {
        var week = CallerBrief.InWeek(
        [
            Text(60 * 24 * 8, "too old"),
            Text(30, "newer"),
            Text(60 * 24 * 2, "filed one", filed: true),
            new CallerMessage(TimelineItemKind.Call, true, Now.AddHours(-1), null, null, false),
        ], Now);

        Assert.Equal(["filed one", "newer"], week.Select(message => message.Text));
    }

    [Fact]
    public void AMessageHeldTwiceCountsOnce()
    {
        var week = CallerBrief.InWeek([Text(5, "Calling you now."), Text(5, "Calling you now.", filed: true)], Now);

        Assert.Single(week);
    }

    [Fact]
    public void TheLastHourIsTheirOwnWordsNewestLast()
    {
        var week = CallerBrief.InWeek(
        [
            Text(12, "Are you free to talk before practice?"),
            Text(1, "Calling you now."),
            Text(5, "Sure, one sec", incoming: false),
            Text(90, "Earlier today"),
        ], Now);

        var lastHour = CallerBrief.LastHour(week, Now);

        Assert.Equal(["Are you free to talk before practice?", "Calling you now."], lastHour.Select(words => words.Words));
        Assert.All(lastHour, words => Assert.Equal("text", words.Route));
    }

    [Fact]
    public void AnEmailInTheLastHourIsItsSubjectAndOpening()
    {
        var words = Assert.Single(CallerBrief.LastHour(CallerBrief.InWeek([Mail(20, "Saturday", "Can we move pickup to ten?")], Now), Now));

        Assert.Equal("Saturday: Can we move pickup to ten?", words.Words);
        Assert.Equal("email", words.Route);
    }

    [Fact]
    public void TheLastHourKeepsTheNewestFewAndCutsLongOnes()
    {
        var many = Enumerable.Range(1, 9).Select(minute => Text(minute, new string('a', 900))).ToList();

        var lastHour = CallerBrief.LastHour(CallerBrief.InWeek(many, Now), Now);

        Assert.Equal(CallerBrief.MostLastHour, lastHour.Count);
        Assert.All(lastHour, words => Assert.True(words.Words.Length <= CallerBrief.MostLastHourChars + 1));
        Assert.Equal(Now.AddMinutes(-1), lastHour[^1].SentAtUtc);
    }

    [Fact]
    public void ThePromptMarksDirectionKindAndFiling()
    {
        var prompt = CallerBrief.Prompt("Robin Example", CallerBrief.InWeek(
        [
            Text(60, "Can pickup move to ten?", filed: true),
            Text(30, "Yes, ten works", incoming: false),
        ], Now), Now);

        Assert.Contains("Robin Example", prompt, StringComparison.Ordinal);
        Assert.Contains("text from them, filed", prompt, StringComparison.Ordinal);
        Assert.Contains("text from you", prompt, StringComparison.Ordinal);
        Assert.True(prompt.IndexOf("pickup", StringComparison.Ordinal) < prompt.IndexOf("ten works", StringComparison.Ordinal));
    }

    [Fact]
    public void ALongWeekKeepsTheNewestWithinTheCap()
    {
        var week = CallerBrief.InWeek(Enumerable.Range(1, 400).Select(i => Text(i * 10, $"message {i} " + new string('x', 200))).ToList(), Now);

        var prompt = CallerBrief.Prompt("Robin", week, Now);

        Assert.True(prompt.Length <= CallerBrief.MostPromptChars + 400);
        Assert.Contains("message 1 ", prompt, StringComparison.Ordinal);
        Assert.DoesNotContain("message 400 ", prompt, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("\"Robin wants to move pickup.\"", "Robin wants to move pickup.")]
    public void TheSummaryIsTheReplyTrimmed(string? reply, string? expected)
    {
        Assert.Equal(expected, CallerBrief.Summary(reply));
    }

    [Fact]
    public void ALongSummaryEndsAtASentence()
    {
        var reply = string.Join(' ', Enumerable.Repeat("Robin asked about the pickup time on Saturday.", 20));

        var summary = CallerBrief.Summary(reply)!;

        Assert.True(summary.Length <= CallerBrief.MostSummaryChars);
        Assert.EndsWith(".", summary, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Jordan Sample", "JS")]
    [InlineData("Robin", "R")]
    [InlineData("Mary Ann de la Cruz", "MC")]
    [InlineData("555-0142", "?")]
    [InlineData("Unknown caller", "?")]
    [InlineData("", "?")]
    public void ACallerWithNoPhotoHasInitials(string caller, string expected)
    {
        Assert.Equal(expected, CallerBrief.Initials(caller));
    }

    [Theory]
    [InlineData("tel:+15555550142", "+15555550142")]
    [InlineData("tel:555-0142", "555-0142")]
    [InlineData("mailto:someone@example.com", null)]
    [InlineData(null, null)]
    public void TheNumberComesFromThePersonsTelAddress(string? uri, string? expected)
    {
        Assert.Equal(expected, CallerBrief.NumberFrom(uri));
    }

    [Fact]
    public void ANumberAsTheTitleIsItsOwnNumber()
    {
        Assert.Equal("555-0142", CallerBrief.NumberFrom(null, "555-0142"));
        Assert.Null(CallerBrief.NumberFrom(null, "Robin Example"));
    }

    [Fact]
    public void LogLinesCarryCountsNeverWords()
    {
        var line = CallerBrief.Line(found: true, weekCount: 5, lastHourCount: 2, summary: CallerBriefOutcome.Written, photo: true);

        Assert.Equal("CALLER BRIEF found, 5 this week, 2 in the last hour, photo, summary written", line);
        Assert.Equal("CALLER BRIEF not found", CallerBrief.Line(found: false, 0, 0, CallerBriefOutcome.None, photo: false));
    }
}

public class CallerBriefGatherTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 2, 18, 0, 0, TimeSpan.Zero);

    private static TimelineItem Item(string key, TimeSpan ago, string words, TimelineItemKind kind = TimelineItemKind.Message) =>
        new(kind, key, Now - ago, words, Incoming: true, SourceId: key + words);

    [Fact]
    public void AFiledEmailFromTheSamePersonCountsBesideTheirTexts()
    {
        var resolver = new IdentityMap([["5550142", "robin@example.com"]], [], []);
        var thread = resolver.ResolveThreadKey("5550142");
        var week = CallerBrief.Gather(
            resolver, thread,
            [Item("5550142", TimeSpan.FromHours(2), "Call me"), Item("5550199", TimeSpan.FromHours(1), "Someone else")],
            [Item("robin@example.com", TimeSpan.FromDays(2), "About Saturday", TimelineItemKind.Email)],
            Now);

        Assert.Equal(2, week.Count);
        Assert.True(week[0].Filed);
        Assert.Equal("About Saturday", week[0].Text);
        Assert.False(week[1].Filed);
    }

    [Fact]
    public void AnEmailIsReadByItsBody()
    {
        var item = Item("robin@example.com", TimeSpan.FromHours(1), "Snippet", TimelineItemKind.Email) with { Subject = "Plans", Body = "The whole body" };
        var message = CallerBrief.Message(item, filed: false);
        Assert.Equal("Plans", message.Subject);
        Assert.Equal("The whole body", message.Text);
    }
}

public class CallerBriefStateTests
{
    private static readonly DateTimeOffset Asked = new(2026, 3, 2, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ItReadsUntilPostAnswers()
    {
        var state = CallerBriefState.Asked("r1", Asked);
        Assert.Equal(WeekShows.Reading, state.Week(Asked.AddSeconds(2)));
        Assert.Equal(WeekShows.Reading, state.WithFound(3, [], null).Week(Asked.AddSeconds(3)));
    }

    [Fact]
    public void ASummaryShows()
    {
        var state = CallerBriefState.Asked("r1", Asked).WithFound(3, [], null).WithSummary("Robin asked about Saturday.");
        Assert.Equal(WeekShows.Summary, state.Week(Asked.AddSeconds(5)));
        Assert.Equal("Robin asked about Saturday.", state.Summary);
    }

    [Fact]
    public void AQuietWeekOrNoSummaryShowsNothing()
    {
        Assert.Equal(WeekShows.Nothing, CallerBriefState.Asked("r1", Asked).WithFound(0, [], null).Week(Asked.AddSeconds(1)));
        Assert.Equal(WeekShows.Nothing, CallerBriefState.Asked("r1", Asked).WithFound(3, [], null).WithSummary(null).Week(Asked.AddSeconds(1)));
    }

    [Fact]
    public void ItStopsReadingWhenPostNeverAnswers()
    {
        var state = CallerBriefState.Asked("r1", Asked);
        Assert.Equal(WeekShows.Nothing, state.Week(Asked + CallerBriefState.Patience + TimeSpan.FromSeconds(1)));
    }

    [Theory]
    [InlineData("Robin Ash", "Reading this week’s messages with Robin…")]
    [InlineData("555-0142", "Reading this week’s messages…")]
    [InlineData("Unknown caller", "Reading this week’s messages…")]
    public void TheStatusLineNamesTheCallerByFirstName(string caller, string expected) =>
        Assert.Equal(expected, CallerBriefWords.Reading(caller));

    [Fact]
    public void TheLastHourSaysWhenAndHow()
    {
        var words = new LastHourWords("On my way", Asked.AddMinutes(-12), "text");
        Assert.Equal("12m ago · text", CallerBriefWords.When(words, Asked, TimeZoneInfo.Utc));
    }
}
