using Android.App;
using Android.Content;
using Codex.Ui;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Hardcover.Domain.Vault;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// Flyleaf's one-shot hand-over of the vault passphrase (H25, plan §5.4): an explicit, ordered broadcast under the
/// signature permission <see cref="HardcoverContract.VaultHandoverPermission"/>. A readable one is kept in Hardcover's
/// own preferences (no backup) and answered kept; the passphrase is never logged. Then the lockdown file is read.
/// </summary>
[BroadcastReceiver(
    Name = HardcoverIdentity.VaultHandoverReceiverName,
    Permission = HardcoverContract.VaultHandoverPermission,
    Exported = true)]
[IntentFilter([HardcoverContract.VaultHandoverAction])]
public class VaultHandoverReceiver : BroadcastReceiver
{
    private const string Contract = "vault-handover";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }
        // A hand-over with no version is refused (VaultHandover), unlike most contracts, which read none as v1: the
        // passphrase is never accepted from a sender that predates this contract.
        var version = intent.HasExtra(ContractBroadcast.VersionExtra)
            ? ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0))
            : (int?)null;
        if (version is { } v)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, v));
            if (!ContractBroadcast.Accepts(v))
            {
                ResultCode = (Result)HardcoverContract.ResultRefused;
                return;
            }
        }
        var passphrase = intent.GetStringExtra(HardcoverContract.PassphraseExtra);
        var verdict = VaultHandover.Read(version, passphrase);
        if (verdict.Kept)
        {
            VaultPassphraseStore.Passphrase = passphrase!;
            new HardcoverState(context).VaultKept = true;
        }
        ResultCode = (Result)verdict.ResultCode;
        HeadLog.Info(LogSources.Contract(Contract), verdict.LogLine);

        if (verdict.Kept)
        {
            var pending = GoAsync();
            var app = context.ApplicationContext ?? context;
            Task.Run(async () =>
            {
                try
                {
                    await LockdownReader.ReadAsync(app, CancellationToken.None);
                }
                finally
                {
                    pending?.Finish();
                }
            });
        }
    }
}
