using Android.Content;
using Codex.Ui;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Lockdown;
using Storyworthtelling.Voice;

namespace Hardcover;

/// <summary>
/// Reads the sealed lockdown file Flyleaf writes (plan §5.4) with the passphrase Flyleaf handed over and Hardcover's
/// own Google sign-in, chooses what to enforce (<see cref="LockdownChoice"/>, H23) and keeps it. Read-only: in
/// release 2 Hardcover never writes the file. One read at a time; a failure is logged in words and tried again on
/// the next hand-over, worker run or tap.
/// </summary>
public static class LockdownReader
{
    private const string Tag = "HardcoverLockdown";
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<string> ReadAsync(Context context, CancellationToken cancellationToken)
    {
        var app = context.ApplicationContext ?? context;
        if (!await Gate.WaitAsync(0, cancellationToken))
        {
            return "Already reading the lockdown file.";
        }
        try
        {
            var state = new HardcoverState(app);
            if (!VaultPassphraseStore.IsSet)
            {
                const string waiting = "Waiting for Flyleaf to hand over the vault passphrase.";
                state.NoteUnread(waiting);
                return waiting;
            }
            if (!VoiceGoogleAccount.IsSignedIn)
            {
                const string signIn = "Sign in to Google so Hardcover can read the lockdown file.";
                state.NoteUnread(signIn);
                return signIn;
            }

            var drive = SecretsVaultAccess.DriveFactory(new VoiceGoogleAccount().GetAccessToken, "Hardcover");
            var file = new LockdownFile(new DriveTextFile(drive, HardcoverIdentity.LockdownFileName, SharedDriveFileIds.Store,
                readCache: DriveReadCache.Shared));
            var load = await file.ReadAsync(VaultPassphraseStore.Passphrase, cancellationToken);
            var choice = LockdownChoice.Choose(state.LockdownCopy, load);
            HeadLog.Info(Tag, choice.LogLine);
            if (choice.Source == LockdownSource.Strictest)
            {
                var why = $"The lockdown file couldn’t be read ({load.Status}).";
                state.NoteUnread(why);
                return why;
            }

            var summary = LockdownSummary.Words(choice.Snapshot);
            state.Remember(choice.Snapshot, summary);
            return summary;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            HeadLog.Quiet(LogSources.Drive, "The lockdown file couldn’t be read", e);
            var why = "The lockdown file couldn’t be read: " + PlainError.Describe(e, "Drive");
            new HardcoverState(app).NoteUnread(why);
            return why;
        }
        finally
        {
            Gate.Release();
        }
    }
}
