using Codex.Domain.Music;
using Codex.Domain.Policy;
using Codex.Domain.Web;
using Xunit;

namespace Codex.Tests.Web;

/// <summary>
/// A sign-in in the restricted browser ends with a link back to the app that asked. Every app's is handed on
/// (owner's ruling, Dec 2026), with no list of apps to keep.
/// </summary>
public class ReturnLinkTests
{
    private const string Tickets = "com.example.tickets";

    [Theory]
    [InlineData("tickets://oauth/callback?code=abc&state=xyz")]
    [InlineData("com.example.tickets:/oauth2redirect?code=abc")]
    [InlineData("cfa://order.chick-fil-a.com/oauth2/callback?code=abc")]
    [InlineData("tickets_app://oauth?code=abc")]
    [InlineData("tickets://signed-out")]
    public void AnyAppsOwnLink_IsAReturnLink(string link)
    {
        Assert.Equal(new ReturnLink(link, null), ReturnLink.Read(link));
    }

    [Fact]
    public void ScoresTidalRedirect_IsAReturnLink()
    {
        var link = TidalSignIn.RedirectUri + "?code=abc&state=xyz";
        Assert.Equal(link, ReturnLink.Read(link)?.Link);
    }

    // Links that act on the phone or reach the store, a file or the page itself, rather than going back to an app.
    [Theory]
    [InlineData("https://example.com/")]
    [InlineData("HTTP://example.com/")]
    [InlineData("market://details?id=com.example.tickets")]
    [InlineData("MARKET://details?id=com.example.tickets")]
    [InlineData("android-app://com.android.vending/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///sdcard/a.html")]
    [InlineData("content://com.example/1")]
    [InlineData("data:text/html,hi")]
    [InlineData("about:blank")]
    [InlineData("tel:5550100")]
    [InlineData("sms:5550100")]
    [InlineData("mailto:a@example.com")]
    [InlineData("googlechrome://navigate?url=https://example.com")]
    [InlineData("no scheme here")]
    [InlineData("")]
    public void AnythingElse_IsNot(string link)
    {
        Assert.Null(ReturnLink.Read(link));
    }

    [Fact]
    public void AnIntentLink_IsReadForItsLinkAndPackageAlone()
    {
        Assert.Equal(
            new ReturnLink("tickets://oauth/callback?code=abc", Tickets),
            ReturnLink.Read("intent://oauth/callback?code=abc#Intent;scheme=tickets;package=com.example.tickets;"
                + "component=com.example.tickets/.Secret;S.browser_fallback_url=https%3A%2F%2Fexample.com;end"));
    }

    [Theory]
    [InlineData("intent://details?id=x#Intent;scheme=market;package=com.android.vending;end")]
    [InlineData("intent://example.com/#Intent;scheme=https;package=com.android.chrome;end")]
    [InlineData("intent://oauth#Intent;package=com.example.tickets;end")]
    [InlineData("intent://oauth")]
    [InlineData("intent:#Intent;action=android.settings.SETTINGS;end")]
    public void AnIntentLinkToAnythingElse_IsNot(string link)
    {
        Assert.Null(ReturnLink.Read(link));
    }

    [Fact]
    public void ItGoesToTheAppThatOpenedThePage_WhenSeveralOpenIt()
    {
        Assert.Equal(Tickets, Aim("tickets://back", ["com.example.other", Tickets], opener: Tickets)?.Package);
    }

    [Fact]
    public void ItGoesToTheOneAppThatOpensIt_WhoeverOpenedThePage()
    {
        Assert.Equal(Tickets, Aim("tickets://back", [Tickets], opener: null)?.Package);
        Assert.Equal(Tickets, Aim("tickets://back", [Tickets], opener: "com.example.other")?.Package);
    }

    // Never guessed: a sign-in code is not given to whichever app happened to come first.
    [Fact]
    public void SeveralAppsAndNoOpenerAmongThem_IsThePersonsChoice()
    {
        var aim = Aim("tickets://back", ["com.example.a", "com.example.b"], opener: null);
        Assert.NotNull(aim);
        Assert.Null(aim.Package);
    }

    [Fact]
    public void AnIntentLinksPackage_IsTheOnlyOneItGoesTo()
    {
        const string link = "intent://back#Intent;scheme=tickets;package=com.example.tickets;end";
        Assert.Equal(Tickets, Aim(link, ["com.example.other", Tickets], opener: "com.example.other")?.Package);
        Assert.Null(Aim(link, ["com.example.other"], opener: "com.example.other"));
    }

    [Theory]
    [InlineData(PolicyContext.PlayStorePackage)]
    [InlineData(PolicyContext.SettingsPackage)]
    [InlineData(PolicyContext.LoginBrowserPackage)]
    public void NothingOpensTheStoreSettingsOrChrome(string package)
    {
        Assert.Null(Aim("tickets://back", [package], opener: package));
    }

    [Fact]
    public void WithNoAppToOpenIt_ItGoesNowhere()
    {
        Assert.Null(Aim("tickets://back", [], opener: Tickets));
    }

    // An app may take its answer on a web address of its own (an Android App Link).
    [Theory]
    [InlineData("https://auth.example.net/done?code=abc&state=xyz", true)]
    [InlineData("https://example.com/callback?code=abc&state=xyz", false)]
    [InlineData("https://example.com/callback#access_token=abc", false)]
    [InlineData("https://example.net/tickets/4", true)]
    public void AWebAddressTheOpenerOpens_GoesBackToIt(string target, bool offSite)
    {
        Assert.True(ReturnLink.IsWebReturn(target, offSite));
        Assert.Equal(Tickets, ReturnLink.AimWeb(target, offSite, [Tickets, "com.example.other"], Tickets)?.Package);
    }

    [Theory]
    // The sign-in's own pages stay in the browser, though the app opens addresses on that site.
    [InlineData("https://example.com/login", false)]
    [InlineData("https://example.com/authorize?client_id=1&state=xyz&response_type=code", false)]
    [InlineData("https://example.com/login?code=1&client_id=1", false)]
    public void TheSignInsOwnPages_StayInTheBrowser(string target, bool offSite)
    {
        Assert.False(ReturnLink.IsWebReturn(target, offSite));
        Assert.Null(ReturnLink.AimWeb(target, offSite, [Tickets], Tickets));
    }

    [Fact]
    public void AWebAddress_NeverGoesToAnAppThatDidNotOpenThePage()
    {
        const string target = "https://auth.example.net/done?code=abc";
        Assert.Null(ReturnLink.AimWeb(target, true, ["com.example.other"], Tickets));
        Assert.Null(ReturnLink.AimWeb(target, true, ["com.example.other"], null));
        Assert.Null(ReturnLink.AimWeb(target, true, [PolicyContext.LoginBrowserPackage], PolicyContext.LoginBrowserPackage));
    }

    private static ReturnAim? Aim(string link, string[] opens, string? opener) => ReturnLink.Read(link)?.Aim(opens, opener);
}
