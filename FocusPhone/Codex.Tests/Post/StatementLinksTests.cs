using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

public class StatementLinksTests
{
    [Fact]
    public void AContactLinkedToAnAccountNamesIt()
    {
        var links = StatementLinks.Empty.Link(new[] { "Statements@Example.com" }, "  Juniper Savings ");

        Assert.Equal("Juniper Savings", links.AccountFor("statements@example.com"));
    }

    [Fact]
    public void AnUnlinkedContactHasNoAccount()
    {
        Assert.Null(StatementLinks.Empty.AccountFor("someone@example.com"));
    }

    [Fact]
    public void ABlankNameRemovesTheLink()
    {
        var links = StatementLinks.Empty.Link(["a@example.com"], "Juniper Savings").Link(["a@example.com"], "   ");

        Assert.Null(links.AccountFor("a@example.com"));
    }

    [Fact]
    public void EveryAddressOfOneContactTakesTheLink()
    {
        var links = StatementLinks.Empty.Link(["a@example.com", "b@example.com"], "Juniper Savings");

        Assert.Equal("Juniper Savings", links.AccountFor("b@example.com"));
        Assert.Equal("Juniper Savings", links.AnyFor(["x@example.com", "b@example.com"]));
    }

    [Fact]
    public void ALongNameIsCutAndTheCodecRoundTripsAndToleratesDamage()
    {
        var links = StatementLinks.Empty.Link(["a@example.com"], new string('x', 500));
        Assert.Equal(StatementLinks.MaxName, links.AccountFor("a@example.com")!.Length);

        var back = StatementLinksCodec.Decode(StatementLinksCodec.Encode(links));
        Assert.Equal(links.AccountFor("a@example.com"), back.AccountFor("a@example.com"));
        Assert.Null(StatementLinksCodec.Decode("{nope").AccountFor("a@example.com"));
    }
}
