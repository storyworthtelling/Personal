using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Policy;

/// <summary>Hardcover plan §6.3–§6.6: what Flyleaf draws depends on who holds the lockdown.</summary>
public class LockdownRoleTests
{
    [Fact]
    public void FlyleafHoldingTheLockdownKeepsItsOwnAdminAndNoSuspendToo()
    {
        var role = LockdownRole.For(flyleafIsOwner: true, hardcoverIsOwner: false);

        Assert.Equal(LockdownRole.Holder, role);
        Assert.Equal(AdminRow.Flyleafs, LockdownRole.Admin(role));
        Assert.False(LockdownRole.OffersSuspendToo(role));
    }

    [Fact]
    public void HardcoverHoldingItMakesFlyleafDormant_AdminOpensHardcoverAndTheCardOffersSuspendToo()
    {
        var role = LockdownRole.For(flyleafIsOwner: false, hardcoverIsOwner: true);

        Assert.Equal(LockdownRole.Dormant, role);
        Assert.Equal(AdminRow.Hardcovers, LockdownRole.Admin(role));
        Assert.True(LockdownRole.OffersSuspendToo(role));
    }

    [Fact]
    public void WithNeitherOwnerFlyleafIsAPlainLauncher_NoAdminRowAndNoSuspendToo()
    {
        // H31: Hardcover missing or not owner, and Flyleaf not owner either: the shelf, and nothing of the lockdown.
        var role = LockdownRole.For(flyleafIsOwner: false, hardcoverIsOwner: false);

        Assert.Equal(LockdownRole.Plain, role);
        Assert.Equal(AdminRow.None, LockdownRole.Admin(role));
        Assert.False(LockdownRole.OffersSuspendToo(role));
    }
}
