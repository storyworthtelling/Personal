using Codex.Infrastructure.Lockdown;
using Storyworthtelling.Updates;
using Xunit;

namespace Codex.Tests.Lockdown;

/// <summary>
/// H25: Flyleaf hands Hardcover the vault passphrase once Hardcover is installed, and never again once it has
/// answered kept. A refusal or silence is tried again a day later, never in a loop; nothing about the passphrase
/// reaches the log.
/// </summary>
public class HardcoverHandoverPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 9, 0, 0, TimeSpan.Zero);

    private static HandoverFacts Facts(bool installed = true, bool kept = false, bool passphrase = true, DateTimeOffset? lastTried = null) =>
        new(installed, kept, passphrase, lastTried);

    [Fact]
    public void ItIsSentOnceHardcoverIsInstalled()
    {
        Assert.True(HardcoverHandoverPlan.Due(Facts(), Now));
    }

    [Fact]
    public void NothingIsSentToAPhoneWithoutHardcover()
    {
        Assert.False(HardcoverHandoverPlan.Due(Facts(installed: false), Now));
    }

    [Fact]
    public void NothingIsSentWithoutAPassphrase()
    {
        Assert.False(HardcoverHandoverPlan.Due(Facts(passphrase: false), Now));
    }

    [Fact]
    public void NothingIsSentOnceKept()
    {
        Assert.False(HardcoverHandoverPlan.Due(Facts(kept: true), Now));
    }

    [Fact]
    public void ARefusalIsTriedAgainADayLaterNotSooner()
    {
        Assert.False(HardcoverHandoverPlan.Due(Facts(lastTried: Now.AddHours(-23)), Now));
        Assert.True(HardcoverHandoverPlan.Due(Facts(lastTried: Now.AddHours(-24)), Now));
    }

    [Theory]
    [InlineData(HardcoverContract.ResultKept, "HARDCOVER handover kept")]
    [InlineData(HardcoverContract.ResultRefused, "HARDCOVER handover refused")]
    [InlineData(7, "HARDCOVER handover refused")]
    public void TheAnswerIsSaidInWords(int resultCode, string line)
    {
        Assert.Equal(line, HardcoverHandoverPlan.Line(resultCode));
        Assert.Equal(resultCode == HardcoverContract.ResultKept, HardcoverHandoverPlan.Kept(resultCode));
    }
}
