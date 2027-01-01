using Android.Content;
using Codex.Ui;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Lockdown;
using Storyworthtelling.Voice;

namespace Hardcover;

/// <summary>
/// The lockdown Hardcover holds, once it is the owner (release 3): what a pass enforces, what every Admin act edits,
/// and what Hardcover writes back to the sealed Drive file (Flyleaf stops writing it, plan §6.3). An edit is kept at
/// once, then the whole policy is applied again and the file written after it. The write is best effort: a failure
/// is logged in words and tried again after the next edit or policy pass.
/// </summary>
public static class LockdownKeeper
{
    private const string Tag = "HardcoverLockdown";
    private static readonly SemaphoreSlim WriteGate = new(1, 1);
    private static int again;

    /// <summary>What to enforce: the copy Hardcover chose, or with none the strictest lockdown (H23).</summary>
    public static LockdownSnapshot Current(Context context) =>
        new HardcoverState(context).LockdownCopy ?? LockdownSnapshots.Strictest;

    /// <summary>Applies one Admin act's change, keeps it, re-applies the policy and writes the file.</summary>
    public static void Edit(Context context, Func<LockdownSnapshot, LockdownSnapshot> change)
    {
        var app = context.ApplicationContext ?? context;
        var state = new HardcoverState(app);
        state.Keep(change(state.LockdownCopy ?? LockdownSnapshots.Strictest));
        PolicyManager.ApplyCurrentPolicy(app);
    }

    /// <summary>After a policy pass: writes the copy to Drive if it changed since Drive last confirmed it.</summary>
    public static void WriteInBackground(Context context)
    {
        var app = context.ApplicationContext ?? context;
        Task.Run(async () =>
        {
            Interlocked.Exchange(ref again, 1);
            if (!await WriteGate.WaitAsync(0))
            {
                return; // the write in progress goes once more
            }
            try
            {
                while (Interlocked.Exchange(ref again, 0) == 1)
                {
                    await WriteOnceAsync(app);
                }
            }
            catch (Exception e)
            {
                HeadLog.Quiet(LogSources.Drive, "The lockdown file wasn’t written", e);
            }
            finally
            {
                WriteGate.Release();
            }
        });
    }

    private static async Task WriteOnceAsync(Context context)
    {
        // Only the owner writes: before the transfer the file is Flyleaf's, and a passive Hardcover only reads it.
        if (!PolicyManager.IsDeviceOwner(context) || !VaultPassphraseStore.IsSet || !VoiceGoogleAccount.IsSignedIn)
        {
            return;
        }
        var state = new HardcoverState(context);
        if (state.LockdownCopy is not { } snapshot)
        {
            return; // never write the strictest stand-in over the owner's real choices
        }
        var fingerprint = LockdownSnapshotCodec.Fingerprint(snapshot);
        if (fingerprint == state.WrittenFingerprint)
        {
            return;
        }

        var drive = SecretsVaultAccess.DriveFactory(new VoiceGoogleAccount().GetAccessToken, "Hardcover");
        var file = new LockdownFile(new DriveTextFile(drive, HardcoverIdentity.LockdownFileName, SharedDriveFileIds.Store,
            readCache: DriveReadCache.Shared));
        var result = await file.PublishAsync(snapshot, VaultPassphraseStore.Passphrase, mayCreate: true, CancellationToken.None);
        if (result.Settled)
        {
            state.WrittenFingerprint = fingerprint;
            HeadLog.Info(Tag, result.LogLine);
        }
        else
        {
            HeadLog.Warn(Tag, result.LogLine);
        }
    }
}
