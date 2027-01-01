namespace Storyworthtelling.Updates;

/// <summary>What Flyleaf knows when it asks whether to hand device ownership to Hardcover (plan §6.1).</summary>
/// <param name="HardcoverRelease">The release Hardcover's state provider answers, or null with no Hardcover or one
/// from before release 3, which answers none.</param>
public sealed record TransferFacts(
    bool FlyleafIsOwner,
    int? HardcoverRelease,
    bool VaultKept,
    bool FileRead,
    bool AdminSessionOpen,
    bool LockedSessionOpen);

public enum TransferVerdict
{
    Transfer,
    NotOwner,
    NoHardcover,
    HardcoverTooOld,
    NoPassphrase,
    FileUnread,
    AdminOpen,
    LockedOpen,
}

/// <summary>
/// Whether Flyleaf hands ownership over on this policy pass (owner's ruling, Jan 2027: automatically, as soon as
/// every condition holds). Pure, and shared by the one caller (Flyleaf) and the guard tests; the Android glue is
/// Flyleaf's <c>HardcoverTransfer</c>. A refusal is tried again on the next pass.
/// </summary>
public static class OwnershipTransfer
{
    /// <summary>The first Hardcover release that runs the lockdown, as its state provider's <c>release</c> column says.</summary>
    public const int FirstRelease = 3;

    public static TransferVerdict Decide(TransferFacts facts)
    {
        if (!facts.FlyleafIsOwner) return TransferVerdict.NotOwner;
        if (facts.HardcoverRelease is not { } release) return TransferVerdict.NoHardcover;
        if (release < FirstRelease) return TransferVerdict.HardcoverTooOld;
        if (!facts.VaultKept) return TransferVerdict.NoPassphrase;
        if (!facts.FileRead) return TransferVerdict.FileUnread;
        if (facts.AdminSessionOpen) return TransferVerdict.AdminOpen;
        if (facts.LockedSessionOpen) return TransferVerdict.LockedOpen;
        return TransferVerdict.Transfer;
    }

    public static string Line(TransferVerdict verdict) => verdict switch
    {
        TransferVerdict.Transfer => "TRANSFER done",
        TransferVerdict.NotOwner => "TRANSFER refused: not-owner",
        TransferVerdict.NoHardcover => "TRANSFER refused: no-hardcover",
        TransferVerdict.HardcoverTooOld => "TRANSFER refused: hardcover-too-old",
        TransferVerdict.NoPassphrase => "TRANSFER refused: no-passphrase",
        TransferVerdict.FileUnread => "TRANSFER refused: file-unread",
        TransferVerdict.AdminOpen => "TRANSFER refused: admin-open",
        TransferVerdict.LockedOpen => "TRANSFER refused: locked-session",
        _ => "TRANSFER refused: unknown",
    };

    /// <summary>The transfer's bundle: the contract version and when, nothing else (plan §6.1).</summary>
    public static IReadOnlyDictionary<string, long> Bundle(DateTimeOffset now) => new Dictionary<string, long>
    {
        [HardcoverContract.VersionExtra] = HardcoverContract.Version,
        ["at"] = now.ToUnixTimeMilliseconds(),
    };
}
