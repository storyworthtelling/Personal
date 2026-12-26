using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// An app opens a sign-in in the browser that says it has Custom Tabs, by name. While Flyleaf's didn't say so, every
/// such sign-in went to Chrome, which is suspended outside Admin mode. Head source, read by content, for Flyleaf's
/// browser and Hardcover's copy alike.
/// </summary>
public class CustomTabsGuardTests
{
    [Theory]
    [InlineData("FocusPhone/Flyleaf.Android", "PolicyContext.LauncherPackage")]
    [InlineData("Hardcover/Hardcover.Android", "HardcoverIdentity.ApplicationId")]
    public void TheBrowserOffersCustomTabs(string head, string package)
    {
        var service = LogLoopSource.File($"{head}/BrowserTabsService.cs");

        Assert.Contains($"Name = {package} + \".BrowserTabsService\"", service, StringComparison.Ordinal);
        Assert.Contains("Exported = true", service, StringComparison.Ordinal);
        Assert.Contains("\"android.support.customtabs.action.CustomTabsService\"", service, StringComparison.Ordinal);
        Assert.Contains(": CustomTabsService", service, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FocusPhone/Flyleaf.Android")]
    [InlineData("Hardcover/Hardcover.Android")]
    public void ThePolicyPassSaysWhenItDoes(string head)
    {
        Assert.Contains("BrowserTabsService.Offer(context, plan.OffersCustomTabs)", LogLoopSource.File($"{head}/PolicyManager.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FocusPhone/Flyleaf.Android")]
    [InlineData("Hardcover/Hardcover.Android")]
    public void TheBrowserHandsReturnLinksOn(string head)
    {
        var browser = LogLoopSource.File($"{head}/RestrictedBrowserActivity.cs");

        Assert.Contains("ReturnLinks.Find(", browser, StringComparison.Ordinal);
        Assert.DoesNotContain("cfa", browser, StringComparison.OrdinalIgnoreCase);
    }
}
