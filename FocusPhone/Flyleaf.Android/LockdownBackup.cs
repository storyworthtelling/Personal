using Android.Content;
using Codex.Infrastructure.Lockdown;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Lockdown;
using Storyworthtelling.Voice;

namespace Flyleaf;

/// <summary>
/// Release 1 of the Hardcover move (Hardcover/HARDCOVER-PLAN.md §4): after every policy pass, while Flyleaf is the
/// device owner, the owner's lockdown choices are backed up to <see cref="LockdownFile.FileName"/> in Drive, sealed
/// under the vault passphrase, so Hardcover can read them before the transfer and a factory reset keeps them. What
/// is sent and when is <see cref="LockdownBackupPlan"/>; this reads the stores, sends, and remembers the fingerprint
/// Drive confirmed (prefs <c>lockdown-backup</c>). Best effort: a failure is logged and tried again on the next pass.
/// </summary>
public static class LockdownBackup
{
    private const string Tag = "FlyleafLockdown";
    private const string PrefsName = "lockdown-backup";
    private const string SettledKey = "settled-fingerprint";

    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static int again;

    /// <summary>Starts a backup without waiting; a pass that arrives while one runs is folded into one more run.</summary>
    public static void AfterPolicyPass(Context context)
    {
        var app = context.ApplicationContext ?? context;
        Task.Run(async () =>
        {
            Interlocked.Exchange(ref again, 1);
            if (!await Gate.WaitAsync(0))
            {
                return; // the run in progress sees the flag and goes once more
            }
            try
            {
                while (Interlocked.Exchange(ref again, 0) == 1)
                {
                    await RunOnceAsync(app);
                }
            }
            catch (Exception e)
            {
                HeadLog.Quiet(LogSources.Drive, "The lockdown backup didn’t complete", e);
            }
            finally
            {
                Gate.Release();
            }
        });
    }

    private static async Task RunOnceAsync(Context context)
    {
        // Only the phone holding the lockdown writes it: the partner's Flyleaf is a plain launcher.
        if (!PolicyManager.IsDeviceOwner(context))
        {
            return;
        }

        var snapshot = LockdownBackupPlan.Snapshot(Inputs(context), DateTimeOffset.UtcNow);
        var prefs = context.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        if (!LockdownBackupPlan.Due(snapshot, prefs.GetString(SettledKey, null)))
        {
            return;
        }
        if (!VoiceGoogleAccount.IsSignedIn)
        {
            return; // nothing to write with until Settings' sign-in; the next pass after it sends
        }

        var drive = SecretsVaultAccess.DriveFactory(new VoiceGoogleAccount().GetAccessToken, "Flyleaf");
        var file = new LockdownFile(new DriveTextFile(drive, LockdownFile.FileName, SharedDriveFileIds.Store, readCache: DriveReadCache.Shared));
        var result = await file.PublishAsync(snapshot, VaultPassphraseStore.Passphrase, mayCreate: true, CancellationToken.None);
        if (result.Settled)
        {
            prefs.Edit()!.PutString(SettledKey, LockdownSnapshotCodec.Fingerprint(snapshot))!.Apply();
            HeadLog.Info(Tag, result.LogLine);
        }
        else
        {
            HeadLog.Warn(Tag, result.LogLine);
        }
    }

    private static LockdownInputs Inputs(Context context)
    {
        var blocklist = new BlocklistStore(context);
        var approved = new ApprovedAppsStore(context);
        return new LockdownInputs(
            UnlockDelay: new UnlockStore(context).LoadMachine(new SystemClockAdapter()).Export().UnlockDelay,
            DebuggingLockedDown: blocklist.DebuggingLockedDown,
            ApprovedAppsSeeded: approved.Seeded,
            ApprovedApps: approved.Load(),
            BlockedPackages: blocklist.Load().BlockedPackages,
            SignInSites: blocklist.SignInSites,
            ResetProtectionAccounts: blocklist.ResetProtectionAccounts,
            Ratings: PlayRatings.Load(context));
    }
}
