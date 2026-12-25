using Hardcover.Domain.Policy;

namespace Hardcover.Tests.Policy;

/// <summary>
/// Accounts are added and removed only in an Admin session (audit W7). Flyleaf's Cigna exception is not carried
/// over (owner's ruling, Dec 2026: Cigna is already signed in), so the device-wide restriction holds whatever is
/// installed, and no account type is locked one by one: a type Flyleaf locked is released on the first pass.
/// </summary>
public class AccountsTests
{
    [Fact]
    public void OutsideAdminModeNoAccountMayBeAddedOrRemoved()
    {
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary());

        Assert.Contains(AndroidUserRestrictions.NoModifyAccounts, plan.UserRestrictions);
        Assert.Empty(plan.LockedAccountTypes);
    }

    [Fact]
    public void InAdminModeAccountsMayChange()
    {
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary(adminModeActive: true));

        Assert.DoesNotContain(AndroidUserRestrictions.NoModifyAccounts, plan.UserRestrictions);
    }

    [Fact]
    public void ThereIsNoExceptionForAnyApp()
    {
        var domain = Path.Combine(RepoPaths.HardcoverDomain, "Policy");
        Assert.False(File.Exists(Path.Combine(domain, "AccountLock.cs")));
        Assert.DoesNotContain(Directory.EnumerateFiles(RepoPaths.HardcoverDomain, "*.cs", SearchOption.AllDirectories),
            file => File.ReadAllText(file).Contains("com.cigna", StringComparison.Ordinal));
    }
}
