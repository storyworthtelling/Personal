namespace Index.Domain.Spending;

public enum SpendingSyncOutcome
{
    /// <summary>The totals are as fresh as they can be.</summary>
    Current,

    /// <summary>No vault passphrase, so the sealed file can't be opened or made.</summary>
    NeedsPassphrase,

    /// <summary>The file is there and may not be written over (another passphrase, damaged, or a newer Index's).</summary>
    Locked,

    /// <summary>Drive couldn't be read or written, or no bank answered; tried again next time.</summary>
    TryAgain,
}
