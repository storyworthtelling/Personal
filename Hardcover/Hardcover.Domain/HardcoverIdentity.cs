using Storyworthtelling.Updates;

namespace Hardcover.Domain;

/// <summary>
/// What a phone remembers about Hardcover by name, frozen from its first build and guarded by
/// <c>HardcoverInvariantsTests</c>. Every value is a string literal or built from one, never <c>nameof</c>: renaming
/// a class must not move a registered component, a work row or a stored key.
/// </summary>
public static class HardcoverIdentity
{
    public const string ApplicationId = SuiteApps.HardcoverPackage;

    public const string ApplicationName = ApplicationId + ".HardcoverApplication";

    public const string AdminReceiverName = HardcoverContract.AdminReceiver;

    public const string AdminActivityName = HardcoverContract.AdminActivity;

    public const string BrowserActivityName = HardcoverContract.BrowserActivity;

    public const string VaultHandoverReceiverName = HardcoverContract.VaultHandoverReceiver;

    public const string StateProviderName = ApplicationId + ".HardcoverStateProvider";

    /// <summary>WorkManager keeps a request by its worker's class name, so the registered name is frozen too.</summary>
    public const string UpdateWorkerName = ApplicationId + ".UpdateWorker";

    public const string PolicyWorkerName = ApplicationId + ".PolicyWorker";

    public const string UpdateWorkName = "hardcover-update";

    public const string PolicyWorkName = "hardcover-policy";

    public const string LogUploadWorkName = "log-upload";

    /// <summary>What Hardcover has learned: whether it holds the passphrase, and whether it has read the lockdown file.</summary>
    public const string StatePreferences = "hardcover-state";

    public const string VaultKeptKey = "vault-kept";

    public const string FileReadKey = "file-read";

    /// <summary>What the read-only Admin screen shows of the file it read: counts, in words.</summary>
    public const string FileReadSummaryKey = "file-read-summary";

    public const string PolicyRefusalsKey = "policy-refusals";

    /// <summary>The lockdown this phone last chose (<c>LockdownChoice</c>), as its codec writes it: what a pass enforces.</summary>
    public const string LockdownCopyKey = "lockdown-copy";

    public const string LockdownFileName = "storyworthtelling-hardcover-sealed.json";
}
