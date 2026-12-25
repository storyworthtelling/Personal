using Hardcover.Domain;
using Storyworthtelling.Updates;

namespace Hardcover.Tests.Guard;

/// <summary>
/// What a phone remembers about Hardcover by name, frozen from the first build: the package, the registered
/// components, the work names, the preferences files and the Drive file. Each is spelled out, so moving one is an
/// edit here, not a side effect of a rename. A name Android cannot find fails without a word.
/// </summary>
public class HardcoverInvariantsTests
{
    [Fact]
    public void ThePackageIsFrozen()
    {
        Assert.Equal("com.storyworthtelling.hardcover", HardcoverIdentity.ApplicationId);
        Assert.Equal(SuiteApps.HardcoverPackage, HardcoverIdentity.ApplicationId);
    }

    [Fact]
    public void TheRegisteredComponentsAreFrozen()
    {
        Assert.Equal("com.storyworthtelling.hardcover.HardcoverApplication", HardcoverIdentity.ApplicationName);
        Assert.Equal("com.storyworthtelling.hardcover.HardcoverAdminReceiver", HardcoverIdentity.AdminReceiverName);
        Assert.Equal("com.storyworthtelling.hardcover.AdminActivity", HardcoverIdentity.AdminActivityName);
        Assert.Equal("com.storyworthtelling.hardcover.RestrictedBrowserActivity", HardcoverIdentity.BrowserActivityName);
        Assert.Equal("com.storyworthtelling.hardcover.VaultHandoverReceiver", HardcoverIdentity.VaultHandoverReceiverName);
        Assert.Equal("com.storyworthtelling.hardcover.HardcoverStateProvider", HardcoverIdentity.StateProviderName);
        Assert.Equal("com.storyworthtelling.hardcover.UpdateWorker", HardcoverIdentity.UpdateWorkerName);
        Assert.Equal("com.storyworthtelling.hardcover.PolicyWorker", HardcoverIdentity.PolicyWorkerName);
    }

    [Fact]
    public void TheContractNamesAreTheIdentitysOwn()
    {
        Assert.Equal(HardcoverContract.AdminReceiver, HardcoverIdentity.AdminReceiverName);
        Assert.Equal(HardcoverContract.AdminActivity, HardcoverIdentity.AdminActivityName);
        Assert.Equal(HardcoverContract.BrowserActivity, HardcoverIdentity.BrowserActivityName);
        Assert.Equal(HardcoverContract.VaultHandoverReceiver, HardcoverIdentity.VaultHandoverReceiverName);
    }

    [Fact]
    public void TheWorkNamesAreFrozen()
    {
        Assert.Equal("hardcover-update", HardcoverIdentity.UpdateWorkName);
        Assert.Equal("hardcover-policy", HardcoverIdentity.PolicyWorkName);
        Assert.Equal("log-upload", HardcoverIdentity.LogUploadWorkName);
    }

    [Fact]
    public void ThePreferencesAndTheDriveFileAreFrozen()
    {
        Assert.Equal("hardcover-state", HardcoverIdentity.StatePreferences);
        Assert.Equal("vault-kept", HardcoverIdentity.VaultKeptKey);
        Assert.Equal("file-read", HardcoverIdentity.FileReadKey);
        Assert.Equal("file-read-summary", HardcoverIdentity.FileReadSummaryKey);
        Assert.Equal("policy-refusals", HardcoverIdentity.PolicyRefusalsKey);
        Assert.Equal("lockdown-copy", HardcoverIdentity.LockdownCopyKey);
        Assert.Equal("storyworthtelling-hardcover-sealed.json", HardcoverIdentity.LockdownFileName);
        Assert.Equal(Storyworthtelling.Lockdown.LockdownFile.FileName, HardcoverIdentity.LockdownFileName);
    }
}
