namespace Storyworthtelling.Diagnostics.Tests;

public class RemarkableTrailTests
{
    [Fact]
    public void AJsonReplyIsNamedByItsKeysNeverItsValues()
    {
        var shape = RemarkableTrail.BodyShape("{\"hash\":\"abc123\",\"generation\":7,\"visibleName\":\"My private page title\"}");

        Assert.Equal("json{hash,generation,visibleName}", shape);
        Assert.DoesNotContain("private", shape);
    }

    [Fact]
    public void ATextReplyIsNamedBySizeAndLinesOnly()
    {
        Assert.Equal("text 11B 3 lines", RemarkableTrail.BodyShape("3\nabc\ndef!!"));
        Assert.Equal("empty", RemarkableTrail.BodyShape("  "));
        Assert.Equal("json[2]", RemarkableTrail.BodyShape("[1,2]"));
    }

    [Fact]
    public void AKeyThatCouldCarryAValueIsLeftOut()
    {
        var shape = RemarkableTrail.BodyShape("{\"Bearer eyJhbGciOi\":1,\"ok\":2}");

        Assert.Equal("json{ok}", shape);
    }
}
