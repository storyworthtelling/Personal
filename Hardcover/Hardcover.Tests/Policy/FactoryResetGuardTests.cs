using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

public class FactoryResetGuardTests
{
    [Fact]
    public void NoAccountMeansNoGuard()
    {
        Assert.Empty(FactoryResetGuard.Accounts(["", "  ", null!]));
        Assert.False(FactoryResetGuard.Enabled(FactoryResetGuard.Accounts([])));
    }

    [Fact]
    public void AccountsAreTrimmedAndDeduplicated()
    {
        var accounts = FactoryResetGuard.Accounts([" 123 ", "123", "456"]);
        Assert.Equal(new[] { "123", "456" }, accounts);
        Assert.True(FactoryResetGuard.Enabled(accounts));
    }

    [Theory]
    [InlineData("1234567890123", true)]
    [InlineData("12ab", false)]
    [InlineData("", false)]
    [InlineData("someone@example.com", false)]
    public void OnlyNumericGoogleIdsAreAccepted(string id, bool expected)
    {
        Assert.Equal(expected, FactoryResetGuard.IsGoogleId(id));
    }
}
