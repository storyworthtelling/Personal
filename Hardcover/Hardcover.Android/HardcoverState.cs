using Android.Content;
using Hardcover.Domain;
using Hardcover.Domain.Apps;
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

    /// <summary>Keeps an edited copy (an Admin act, a rating refresh) without touching what the last read found.</summary>
    public void Keep(LockdownSnapshot snapshot) =>
        prefs.Edit()!.PutString(HardcoverIdentity.LockdownCopyKey, LockdownSnapshotCodec.Write(snapshot))!.Apply();

    /// <summary>The fingerprint of the copy Drive last confirmed, so an unchanged lockdown isn't written again.</summary>
    public string? WrittenFingerprint
    {
        get => prefs.GetString(HardcoverIdentity.WrittenFingerprintKey, null);
        set => prefs.Edit()!.PutString(HardcoverIdentity.WrittenFingerprintKey, value)!.Apply();
    }

    /// <summary>Set once ownership arrives (plan §6.2), so the screens and the provider stop saying "waiting".</summary>
    public bool Active
    {
        get => prefs.GetBoolean(HardcoverIdentity.ActiveKey, false);
        set => prefs.Edit()!.PutBoolean(HardcoverIdentity.ActiveKey, value)!.Apply();
    }

    /// <summary>What Flyleaf's shelf last said is hidden for now, and until when.</summary>
    public HiddenForNowList HiddenForNow
    {
        get => HiddenForNowList.Decode(prefs.GetString(HardcoverIdentity.HiddenForNowKey, null)) ?? HiddenForNowList.Empty;
        set => prefs.Edit()!.PutString(HardcoverIdentity.HiddenForNowKey, HiddenForNowList.Encode(value))!.Apply();
    }

    /// <summary>When Flyleaf's Unshelf card last asked to suspend a package, for its undo window (H13).</summary>
    public DateTimeOffset? SuspendAskedAt(string package) =>
        prefs.GetLong(HardcoverIdentity.SuspendAskedKeyPrefix + package, 0) is > 0 and var millis
            ? DateTimeOffset.FromUnixTimeMilliseconds(millis)
            : null;

    public void NoteSuspendAsked(string package, DateTimeOffset at) =>
        prefs.Edit()!.PutLong(HardcoverIdentity.SuspendAskedKeyPrefix + package, at.ToUnixTimeMilliseconds())!.Apply();

    public void NoteUnread(string why) =>
        prefs.Edit()!.PutString(HardcoverIdentity.FileReadSummaryKey, why)!.Apply();
}
