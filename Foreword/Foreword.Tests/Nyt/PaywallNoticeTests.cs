using Foreword.Infrastructure.Nyt;
using Xunit;

namespace Foreword.Tests.Nyt;

public class PaywallNoticeTests
{
    [Theory]
    [InlineData("We are having trouble retrieving the article content.")]
    [InlineData("Please enable JavaScript in your browser settings.")]
    [InlineData("Thank you for your patience while we verify access.")]
    [InlineData("If you are in Reader mode please exit and log into your Times account, or subscribe for all of The Times.")]
    [InlineData("Already a subscriber? Log in.")]
    [InlineData("Want all of the Times? Subscribe.")]
    public void RecognisesTheNoticeSentences(string text) =>
        Assert.True(PaywallNotice.IsNotice(text));

    [Theory]
    [InlineData("The senator said she would not seek another term.")]
    [InlineData("Thank you for your patience, the mayor told the crowd.")]
    [InlineData("")]
    public void LeavesRealParagraphsAlone(string text) =>
        Assert.False(PaywallNotice.IsNotice(text));

    [Fact]
    public void ThePageIsNotReadyWhileTheVerifyingNoticeIsShowing()
    {
        var html = Page("<p>First paragraph.</p><p>We are having trouble retrieving the article content.</p>");

        Assert.Equal(PageReadiness.Verdict.Wait, PageReadiness.Decide(html, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void ThePageIsReadyOnceTheBodyHasNoNotice()
    {
        var html = Page("<p>First paragraph.</p><p>Second paragraph.</p>");

        Assert.Equal(PageReadiness.Verdict.Ready, PageReadiness.Decide(html, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void ANoscriptNoticeIsNotWhatTheReaderSees()
    {
        // The page ships the "enable JavaScript" line inside <noscript> all the time; waiting on it
        // would hold every article for the whole timeout.
        var html = Page("<p>First paragraph.</p>") +
                   "<noscript><p>Please enable JavaScript in your browser settings.</p></noscript>";

        Assert.Equal(PageReadiness.Verdict.Ready, PageReadiness.Decide(html, TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void ABodyWithNoParagraphsYetIsNotReady()
    {
        Assert.Equal(PageReadiness.Verdict.Wait, PageReadiness.Decide(Page(""), TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public void ThePageIsTakenAsItIsOnceTheWaitRunsOut()
    {
        var html = Page("<p>First.</p><p>Thank you for your patience while we verify access.</p>");

        Assert.Equal(PageReadiness.Verdict.GiveUp, PageReadiness.Decide(html, PageReadiness.Patience));
    }

    private static string Page(string paragraphs) =>
        $"<!DOCTYPE html><html><body><h1>Title</h1><section name=\"articleBody\"><div>{paragraphs}</div></section></body></html>";
}
