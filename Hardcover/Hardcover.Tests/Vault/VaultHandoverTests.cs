using Hardcover.Domain.Vault;
using Storyworthtelling.Updates;

namespace Hardcover.Tests.Vault;

/// <summary>
/// H25: Flyleaf hands Hardcover the vault passphrase once. Hardcover keeps a readable one and answers kept; it
/// refuses a newer contract and an empty passphrase, and never says what it was given.
/// </summary>
public class VaultHandoverTests
{
    [Fact]
    public void APassphraseOfTheCurrentVersionIsKept()
    {
        var verdict = VaultHandover.Read(HardcoverContract.Version, "an invented phrase");

        Assert.True(verdict.Kept);
        Assert.Equal(HardcoverContract.ResultKept, verdict.ResultCode);
        Assert.Equal("VAULT HANDOVER kept", verdict.LogLine);
    }

    [Fact]
    public void ANewerVersionIsRefused()
    {
        var verdict = VaultHandover.Read(HardcoverContract.Version + 1, "an invented phrase");

        Assert.False(verdict.Kept);
        Assert.Equal(HardcoverContract.ResultRefused, verdict.ResultCode);
        Assert.Equal("VAULT HANDOVER refused: newer version", verdict.LogLine);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AnEmptyPassphraseIsRefused(string? passphrase)
    {
        Assert.Equal("VAULT HANDOVER refused: empty",
            VaultHandover.Read(HardcoverContract.Version, passphrase).LogLine);
    }

    [Fact]
    public void AMissingVersionIsRefused()
    {
        Assert.Equal("VAULT HANDOVER refused: no version", VaultHandover.Read(null, "an invented phrase").LogLine);
    }

    [Fact]
    public void TheVerdictNeverCarriesThePassphrase()
    {
        var verdict = VaultHandover.Read(HardcoverContract.Version, "an invented phrase");

        Assert.DoesNotContain("invented", verdict.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("invented", verdict.LogLine, StringComparison.Ordinal);
    }
}
