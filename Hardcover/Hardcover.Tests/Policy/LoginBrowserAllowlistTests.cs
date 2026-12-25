using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

public class LoginBrowserAllowlistTests
{
    // Index connects a bank by opening Plaid's Hosted Link in the login browser. In Admin mode that
    // browser runs under URLBlocklist "*", so the Hosted Link page itself is refused unless its host is
    // on the allowlist. The first hop is therefore the one that has to be reachable, before any bank page.
    [Theory]
    [InlineData("hosted.plaid.com")]
    [InlineData("cdn.plaid.com")]
    public void PlaidHostedLink_IsReachableFromTheLoginBrowser(string host)
    {
        var allowed = PolicyContext.LoginBrowserUrlAllowlist;

        Assert.Contains(allowed, entry => host == entry || host.EndsWith($".{entry}", StringComparison.Ordinal));
    }

    // A bank (or Plaid itself, for a bank without OAuth) may ask "are you a person?" before it lets the
    // sign-in through. The check is served by one of a few captcha providers, never by the bank, so a
    // bank's own site on the owner's list is not enough: the provider has to be reachable too.
    [Theory]
    [InlineData("www.google.com", "/recaptcha/api.js")]
    [InlineData("www.google.com", "/recaptcha/api2/anchor")]
    [InlineData("www.gstatic.com", "/recaptcha/releases/x/recaptcha__en.js")]
    [InlineData("www.recaptcha.net", "/recaptcha/api.js")]
    [InlineData("js.hcaptcha.com", "/1/api.js")]
    [InlineData("newassets.hcaptcha.com", "/captcha/v1/x/static/hcaptcha.html")]
    [InlineData("challenges.cloudflare.com", "/turnstile/v0/api.js")]
    [InlineData("client-api.arkoselabs.com", "/v2/api.js")]
    public void ACaptchaChallengeIsReachableFromTheLoginBrowser(string host, string path)
    {
        Assert.Contains(PolicyContext.LoginBrowserUrlAllowlist, entry => Matches(entry, host, path));
    }

    // Allowing reCAPTCHA must not open the rest of google.com: search is the open web.
    [Theory]
    [InlineData("www.google.com", "/search")]
    [InlineData("www.google.com", "/")]
    public void TheRestOfGoogleStaysBlocked(string host, string path)
    {
        Assert.DoesNotContain(PolicyContext.LoginBrowserUrlAllowlist, entry => Matches(entry, host, path));
    }

    // Chrome's URL filter format, for the shapes the list uses: "host" or "host/path-prefix", where a host
    // also covers its subdomains.
    private static bool Matches(string entry, string host, string path)
    {
        if (entry.Contains("://", StringComparison.Ordinal))
        {
            return false;
        }

        var slash = entry.IndexOf('/');
        var entryHost = slash < 0 ? entry : entry[..slash];
        var entryPath = slash < 0 ? "/" : entry[slash..];
        var hostMatches = host == entryHost || host.EndsWith($".{entryHost}", StringComparison.Ordinal);
        return hostMatches && path.StartsWith(entryPath, StringComparison.Ordinal);
    }
}
