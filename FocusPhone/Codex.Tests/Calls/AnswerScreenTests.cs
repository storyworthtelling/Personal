using Codex.Domain.Calls;
using Xunit;

namespace Codex.Tests.Calls;

/// <summary>
/// Phase 2, release 1: a ringing call keeps an answer screen up. The phone app's own full screen collapses to a
/// strip at the top while the phone is in use, and the lockdown hides that strip, so Flyleaf shows its own screen
/// and answers or declines through Telecom.
/// </summary>
public class AnswerScreenTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ACallerWithNoNameIsAnUnknownCaller(string? title)
    {
        Assert.Equal("Unknown caller", AnswerScreen.Caller(title));
    }

    [Fact]
    public void TheCallerIsTheNotificationsTitle()
    {
        Assert.Equal("Sam Example", AnswerScreen.Caller("  Sam Example "));
    }

    [Fact]
    public void FlyleafAnswersWhenItMay()
    {
        Assert.Equal(AnswerRoute.FlyleafScreen, AnswerScreen.Route(canAnswer: true));
        Assert.Equal(AnswerRoute.DialerScreen, AnswerScreen.Route(canAnswer: false));
    }

    [Fact]
    public void TheScreenStaysWhileTheCallRings()
    {
        Assert.Equal(AnswerScreenStep.Stay, AnswerScreen.Next(CallNoticeKind.Incoming, answered: false));
        Assert.Equal(AnswerScreenStep.Stay, AnswerScreen.Next(CallNoticeKind.Incoming, answered: true));
    }

    [Fact]
    public void AnsweredHereItOpensTheCall()
    {
        Assert.Equal(AnswerScreenStep.OpenInCall, AnswerScreen.Next(CallNoticeKind.Ongoing, answered: true));
    }

    [Fact]
    public void AnsweredElsewhereOrEndedItCloses()
    {
        // A headset button, the watch, or call waiting ending with the first call still on.
        Assert.Equal(AnswerScreenStep.Close, AnswerScreen.Next(CallNoticeKind.Ongoing, answered: false));
        Assert.Equal(AnswerScreenStep.Close, AnswerScreen.Next(CallNoticeKind.None, answered: false));
        Assert.Equal(AnswerScreenStep.Close, AnswerScreen.Next(CallNoticeKind.None, answered: true));
    }

    [Fact]
    public void LogLinesNameTheActNeverTheCaller()
    {
        var lines = new[]
        {
            AnswerScreen.Line(AnswerScreenAct.Shown),
            AnswerScreen.Line(AnswerScreenAct.Answered),
            AnswerScreen.Line(AnswerScreenAct.Declined),
            AnswerScreen.Line(AnswerScreenAct.OpenedPhoneApp),
            AnswerScreen.Line(AnswerScreenAct.AnswerRefused, "SecurityException"),
            AnswerScreen.Line(AnswerScreenAct.DeclineRefused, "SecurityException"),
        };

        Assert.All(lines, line => Assert.StartsWith("CALL ", line, StringComparison.Ordinal));
        Assert.Equal(lines.Length, lines.Distinct().Count());
        Assert.Contains("SecurityException", lines[4], StringComparison.Ordinal);
    }
}
