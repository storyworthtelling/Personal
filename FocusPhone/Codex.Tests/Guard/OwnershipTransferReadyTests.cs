using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Release 1 of the Hardcover move (Hardcover/HARDCOVER-PLAN.md): Flyleaf's admin receiver declares that it can
/// receive device ownership, so Hardcover can hand the phone back if the move has to be undone. Android requires the
/// declaration of the admin that RECEIVES ownership, and refuses a transfer to one without it — with no error until
/// the moment it is needed. The receiver re-applies the policy when ownership arrives, as it does when it is enabled.
/// </summary>
public class OwnershipTransferReadyTests
{
    [Fact]
    public void FlyleafsAdminDeclaresItCanReceiveOwnership()
    {
        var xml = File.ReadAllText(Path.Combine(FlyleafFolder(), "Resources", "xml", "device_admin.xml"));

        Assert.Contains("<support-transfer-ownership", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void FlyleafsAdminReappliesThePolicyWhenOwnershipArrives()
    {
        var source = File.ReadAllText(Path.Combine(FlyleafFolder(), "FocusDeviceAdminReceiver.cs"));
        var start = source.IndexOf("OnTransferOwnershipComplete", StringComparison.Ordinal);

        Assert.True(start >= 0, "FocusDeviceAdminReceiver must override OnTransferOwnershipComplete.");
        Assert.Contains("PolicyManager.ApplyCurrentPolicy", source[start..], StringComparison.Ordinal);
    }

    private static string FlyleafFolder()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".github")))
        {
            dir = dir.Parent;
        }
        return Path.Combine(dir?.FullName ?? throw new DirectoryNotFoundException("No repo root above the tests."),
            "FocusPhone", "Flyleaf.Android");
    }
}
