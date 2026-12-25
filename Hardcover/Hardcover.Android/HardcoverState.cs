using Android.Content;
using Hardcover.Domain;
using Storyworthtelling.Lockdown;

namespace Hardcover;

/// <summary>
/// What Hardcover has learned, in its own preferences (no backup): whether it holds the vault passphrase, whether
/// it has read the lockdown file and what it read, the lockdown it chose, and how many policy refusals it has
/// logged. The keys are <see cref="HardcoverIdentity"/>'s frozen literals.
/// </summary>
public sealed class HardcoverState
{
    private readonly ISharedPreferences prefs;

    public HardcoverState(Context context)
    {
        prefs = (context.ApplicationContext ?? context)
            .GetSharedPreferences(HardcoverIdentity.StatePreferences, FileCreationMode.Private)!;
    }

    public bool VaultKept
    {
        get => prefs.GetBoolean(HardcoverIdentity.VaultKeptKey, false);
        set => prefs.Edit()!.PutBoolean(HardcoverIdentity.VaultKeptKey, value)!.Apply();
    }

    public bool FileRead => prefs.GetBoolean(HardcoverIdentity.FileReadKey, false);

    /// <summary>What the last read found, in words (<c>LockdownSummary</c>), or why nothing was read.</summary>
    public string? FileReadSummary => prefs.GetString(HardcoverIdentity.FileReadSummaryKey, null);

    public int PolicyRefusals => prefs.GetInt(HardcoverIdentity.PolicyRefusalsKey, 0);

    public void CountRefusals(int more)
    {
        if (more > 0)
        {
            prefs.Edit()!.PutInt(HardcoverIdentity.PolicyRefusalsKey, PolicyRefusals + more)!.Apply();
        }
    }

    /// <summary>The lockdown this phone holds, or null when it has never read one.</summary>
    public LockdownSnapshot? LockdownCopy =>
        LockdownSnapshotCodec.Read(prefs.GetString(HardcoverIdentity.LockdownCopyKey, null)) is
            { Status: LockdownReadStatus.Read, Snapshot: { } snapshot } ? snapshot : null;

    public void Remember(LockdownSnapshot snapshot, string summary) =>
        prefs.Edit()!
            .PutString(HardcoverIdentity.LockdownCopyKey, LockdownSnapshotCodec.Write(snapshot))!
            .PutBoolean(HardcoverIdentity.FileReadKey, true)!
            .PutString(HardcoverIdentity.FileReadSummaryKey, summary)!
            .Apply();

    public void NoteUnread(string why) =>
        prefs.Edit()!.PutString(HardcoverIdentity.FileReadSummaryKey, why)!.Apply();
}
