using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Pairing Post with Google Messages takes the cookies of a messages.google.com sign-in, and
/// the sign-in happens in Post's own web view because Chrome keeps its cookies to itself. Which
/// cookies count, when the sign-in is over, and where the page may go are decided here.
/// The values are invented.
/// </summary>
public class MessagesSignInTests
{
    private const string FullHeader =
        "SID=sid-value; HSID=hsid-value; SSID=ssid-value; APISID=apisid-value; "
        + "SAPISID=sapisid-value; OSID=osid-value; __Secure-1PSIDTS=ts-value; NID=unrelated";

    [Fact]
    public void AFullSignInReadsAsComplete()
    {
        var cookies = MessagesSignIn.Read(FullHeader);

        Assert.True(cookies.IsComplete);
        Assert.Empty(cookies.Missing);
        Assert.Equal("sapisid-value", cookies.Cookies["SAPISID"]);
        Assert.Equal("ts-value", cookies.Cookies["__Secure-1PSIDTS"]);
    }

    // Only the cookies pairing uses are handed to the bridge; the rest of what Google set
    // in the web view stays there.
    [Fact]
    public void OnlyThePairingCookiesAreKept()
    {
        var cookies = MessagesSignIn.Read(FullHeader);

        Assert.DoesNotContain("NID", cookies.Cookies.Keys);
        Assert.Equal(7, cookies.Cookies.Count);
    }

    // OSID is set only by messages.google.com itself, so a sign-in that never reached
    // Messages is missing it. Missing names are reported (never values) so the log can say why.
    [Fact]
    public void ASignInThatNeverReachedMessagesIsIncompleteAndSaysWhatIsMissing()
    {
        var cookies = MessagesSignIn.Read("SID=a; HSID=b; SSID=c; APISID=d; SAPISID=e");

        Assert.False(cookies.IsComplete);
        Assert.Equal(["OSID"], cookies.Missing);
    }

    // The timestamp cookie helps but is not required (mautrix-gmessages makes the same call).
    [Fact]
    public void TheTimestampCookieIsOptional()
    {
        var cookies = MessagesSignIn.Read("SID=a; HSID=b; SSID=c; APISID=d; SAPISID=e; OSID=f");

        Assert.True(cookies.IsComplete);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(";;  ; =x; SID")]
    public void NothingUsableReadsAsNothingSignedIn(string? header)
    {
        var cookies = MessagesSignIn.Read(header);

        Assert.False(cookies.IsComplete);
        Assert.Equal(MessagesSignIn.RequiredCookies.Count, cookies.Missing.Count);
    }

    // The same name can come back twice (a host cookie and a domain cookie). The first is
    // the more specific one, and an empty value never counts as a cookie.
    [Fact]
    public void TheFirstNonEmptyValueOfANameWins()
    {
        var cookies = MessagesSignIn.Read("OSID=; OSID=first; OSID=second");

        Assert.Equal("first", cookies.Cookies["OSID"]);
    }

    [Fact]
    public void AValueMayContainAnEqualsSign()
    {
        var cookies = MessagesSignIn.Read("SAPISID=abc/def=ghi");

        Assert.Equal("abc/def=ghi", cookies.Cookies["SAPISID"]);
    }

    [Fact]
    public void TheCookiesTravelToTheBridgeAsAJsonObject()
    {
        var json = MessagesSignIn.Read("SID=a\"b; OSID=c").ToJson();

        Assert.Equal("{\"SID\":\"a\\u0022b\",\"OSID\":\"c\"}", json);
    }

    // The sign-in is over once the page lands on Messages itself; until then it is still
    // on Google's account pages.
    [Theory]
    [InlineData("https://messages.google.com/web/config", true)]
    [InlineData("https://messages.google.com/web/conversations", true)]
    [InlineData("https://accounts.google.com/v3/signin/identifier", false)]
    [InlineData("http://messages.google.com/web/config", false)]
    [InlineData("https://messages.google.com.example.com/web", false)]
    public void TheSignInEndsOnMessages(string url, bool finished)
    {
        Assert.Equal(finished, MessagesSignIn.HasReachedMessages(new Uri(url)));
    }

    // The page may go only to the hosts Google's sign-in uses (exact hosts, never every
    // google.com subdomain: www.google.com is search, and search is the open web).
    [Theory]
    [InlineData("https://accounts.google.com/AccountChooser", true)]
    [InlineData("https://accounts.google.com/v3/signin/challenge/pk", true)]
    [InlineData("https://messages.google.com/web/config", true)]
    [InlineData("https://accounts.youtube.com/accounts/SetSID", true)]
    [InlineData("https://myaccount.google.com/signinoptions", true)]
    [InlineData("https://gds.google.com/web/recoveryoptions", true)]
    [InlineData("https://www.google.com/accounts/recovery", true)]
    [InlineData("https://www.google.com/search?q=anything", false)]
    [InlineData("https://www.google.com/url?q=https://example.com/", false)]
    [InlineData("https://www.google.com/", false)]
    [InlineData("https://translate.google.com/", false)]
    [InlineData("https://sites.google.com/view/anything", false)]
    [InlineData("https://docs.google.com/document/d/x", false)]
    [InlineData("http://accounts.google.com/AccountChooser", false)]
    [InlineData("https://www.youtube.com/watch", false)]
    [InlineData("https://evilgoogle.com/", false)]
    [InlineData("https://accounts.google.com.example.com/", false)]
    [InlineData("https://example.com/", false)]
    public void ThePageStaysOnGoogleSignIn(string url, bool allowed)
    {
        Assert.Equal(allowed, MessagesSignIn.AllowsNavigation(new Uri(url)));
    }

    // What the log says about the cookies at pairing time: names only, never a value.
    [Fact]
    public void TheCookieLineNamesWhatIsThereAndWhatIsMissingButNoValue()
    {
        var line = MessagesSignIn.Read("SID=sid-value; HSID=hsid-value; OSID=osid-value").NamesLine();

        Assert.Equal("cookies present: SID, HSID, OSID; missing: SSID, APISID, SAPISID; optional missing: __Secure-1PSIDTS", line);
        Assert.DoesNotContain("value", line);
    }

    [Fact]
    public void AFullSignInsCookieLineSaysNothingIsMissing()
    {
        var line = MessagesSignIn.Read(FullHeader).NamesLine();

        Assert.Equal("cookies present: SID, HSID, OSID, SSID, APISID, SAPISID, __Secure-1PSIDTS; missing: none", line);
    }

    [Fact]
    public void TheSignInStartsAtGooglesAccountChooserAndContinuesToMessages()
    {
        Assert.Equal("accounts.google.com", MessagesSignIn.StartUrl.Host);
        Assert.Contains("continue=https://messages.google.com/web/config", MessagesSignIn.StartUrl.OriginalString);
    }
}
