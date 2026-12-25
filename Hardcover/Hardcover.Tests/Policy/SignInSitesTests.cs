using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

// A bank's sign-in page has to be reachable from Admin-mode Chrome for Plaid to connect it, but which banks
// the household uses is never written in code (the repository is public). The owner types the sites in Admin
// mode instead, and these are the rules for what may be typed.
public class SignInSitesTests
{
    [Fact]
    public void BlankTurnsTheListOff()
    {
        var read = SignInSites.Read("   ");

        Assert.Null(read.Problem);
        Assert.Empty(read.Sites);
    }

    [Fact]
    public void SitesAreSeparatedByCommasSpacesOrNewLines()
    {
        var read = SignInSites.Read("examplebank.com, login.example-lender.com\nexamplebroker.com");

        Assert.Null(read.Problem);
        Assert.Equal(["examplebank.com", "login.example-lender.com", "examplebroker.com"], read.Sites);
    }

    [Theory]
    [InlineData("https://www.examplebank.com/login?next=1", "www.examplebank.com")]
    [InlineData("HTTP://ExampleBank.COM", "examplebank.com")]
    [InlineData("examplebank.com/", "examplebank.com")]
    [InlineData("examplebank.com.", "examplebank.com")]
    public void APastedAddressKeepsOnlyItsSite(string typed, string site)
    {
        var read = SignInSites.Read(typed);

        Assert.Null(read.Problem);
        Assert.Equal([site], read.Sites);
    }

    [Fact]
    public void ASiteTypedTwiceIsKeptOnce()
    {
        Assert.Equal(["examplebank.com"], SignInSites.Read("examplebank.com ExampleBank.com").Sites);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("*.com")]
    [InlineData("com")]
    [InlineData(".com")]
    [InlineData("example bank")]
    [InlineData("exa_mple.com")]
    [InlineData("example..com")]
    [InlineData("-example.com")]
    [InlineData("ftp://example.com")]
    public void AnythingButASiteIsRefusedAndNothingIsKept(string typed)
    {
        var read = SignInSites.Read($"examplebank.com, {typed}");

        Assert.NotNull(read.Problem);
        Assert.Empty(read.Sites);
    }

    [Fact]
    public void TheRefusalDoesNotRepeatWhatWasTyped()
    {
        var read = SignInSites.Read("exa_mple.com");

        Assert.DoesNotContain("exa_mple", read.Problem!, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAllowlistIsTheBuiltInOneWithTheOwnersSitesAfterIt()
    {
        var list = SignInSites.Allowlist(["examplebank.com"]);

        Assert.Equal(PolicyContext.LoginBrowserUrlAllowlist, list.Take(PolicyContext.LoginBrowserUrlAllowlist.Count));
        Assert.Equal("examplebank.com", list[^1]);
    }

    [Fact]
    public void AStoredSiteThatIsNoLongerValidIsLeftOut()
    {
        var list = SignInSites.Allowlist(["examplebank.com", "*", "com"]);

        Assert.Equal(PolicyContext.LoginBrowserUrlAllowlist.Count + 1, list.Count);
        Assert.DoesNotContain("*", list);
    }

    [Fact]
    public void ASiteAlreadyBuiltInIsNotListedTwice()
    {
        var list = SignInSites.Allowlist(["plaid.com"]);

        Assert.Equal(PolicyContext.LoginBrowserUrlAllowlist.Count, list.Count);
    }
}
