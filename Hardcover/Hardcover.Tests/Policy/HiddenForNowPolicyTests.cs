using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

/// <summary>An app hidden for now is suspended until it's back, an allowlisted one included.</summary>
public class HiddenForNowPolicyTests
{
    private const string Bargain = "com.example.bargain";

    private static PolicyPlan Plan(params string[] hidden) => PolicyPlanBuilder.Build(new PolicyContext(
        OwnPackages: PolicyContext.FocusPhonePackages,
        BrowserPackages: new HashSet<string>(),
        OtherHomePackages: new HashSet<string>(),
        DebuggingLockedDown: false,
        NeverVisiblePackages: new HashSet<string>(),
        AdminModeActive: false,
        SystemRecentsPackage: "com.example.recents",
        HiddenForNowPackages: hidden.ToHashSet()));

    [Fact]
    public void AHiddenAppIsSuspendedAndReleasedOnceItIsBack()
    {
        Assert.Contains(Bargain, Plan(Bargain).SuspendedPackages);
        Assert.DoesNotContain(Bargain, Plan().SuspendedPackages);
    }

    [Fact]
    public void TheAllowlistDoesNotKeepAHiddenAppRunning()
    {
        var plan = Plan(PolicyContext.GeminiPackage);

        Assert.Contains(PolicyContext.GeminiPackage, plan.SuspendedPackages);
        Assert.DoesNotContain(PolicyContext.GeminiPackage, plan.RunnablePackages);
    }

    [Fact]
    public void NothingThePhoneNeedsIsEverSuspendedByIt()
    {
        var plan = Plan("com.example.recents", PolicyContext.SettingsPackage, PolicyContext.PlayStorePackage, PolicyContext.AudioPackage);

        Assert.Empty(plan.SuspendedPackages);
    }
}
