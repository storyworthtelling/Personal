using Hardcover.Domain.Policy;

namespace Hardcover.Tests.Policy;

/// <summary>An ordinary context for the release-2 rules: invented packages, Admin mode closed unless asked.</summary>
internal static class PolicyContexts
{
    public static PolicyContext Ordinary(bool adminModeActive = false, bool hotspotOpen = false, bool debuggingLockedDown = true) =>
        new(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: new HashSet<string> { PolicyContext.LoginBrowserPackage, "com.example.browser" },
            OtherHomePackages: new HashSet<string> { "com.example.home" },
            DebuggingLockedDown: debuggingLockedDown,
            NeverVisiblePackages: new HashSet<string> { "com.example.game" },
            AdminModeActive: adminModeActive,
            HotspotOpen: hotspotOpen);
}
