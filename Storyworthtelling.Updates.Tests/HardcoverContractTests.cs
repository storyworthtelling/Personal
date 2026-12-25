namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// The names both ends of a Hardcover contract compile (plan §3): every component and permission sits under
/// Hardcover's frozen package, and none is repeated, since a component Android cannot find fails without a word.
/// </summary>
public class HardcoverContractTests
{
    private static IReadOnlyList<string> Names() =>
    [
        HardcoverContract.AdminReceiver,
        HardcoverContract.AdminActivity,
        HardcoverContract.BrowserActivity,
        HardcoverContract.VaultHandoverReceiver,
        HardcoverContract.VaultHandoverAction,
        HardcoverContract.VaultHandoverPermission,
        HardcoverContract.StateAuthority,
        HardcoverContract.ReadStatePermission,
        HardcoverContract.OpenAdminPermission,
    ];

    [Fact]
    public void EveryNameIsUnderHardcoversPackage()
    {
        Assert.Equal("com.storyworthtelling.hardcover", HardcoverContract.Package);
        Assert.All(Names(), name => Assert.StartsWith(HardcoverContract.Package + ".", name, StringComparison.Ordinal));
    }

    [Fact]
    public void NoNameIsUsedTwice()
    {
        Assert.Equal(Names().Count, Names().Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheStateColumnsAreFixed()
    {
        // Release 3's transfer reads VaultKept and FileRead; Flyleaf's screens read the rest. Renaming one is a
        // wire change, so the list is spelled out.
        Assert.Equal(
            ["is_owner", "admin_active", "admin_until", "vault_kept", "file_read", "suspended", "hotspot_reason", "policy_refusals"],
            HardcoverContract.StateColumns);
    }
}
