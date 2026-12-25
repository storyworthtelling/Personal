using Android.App;
using Android.Content;
using Codex.Infrastructure.Lockdown;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Flyleaf;

/// <summary>
/// Release 2 of the Hardcover move (H25, plan §5.4): hands Hardcover the vault passphrase, once, so it can read the
/// lockdown file Flyleaf writes. An explicit, ordered broadcast to Hardcover's receiver under the signature permission
/// <see cref="HardcoverContract.VaultHandoverPermission"/>; Hardcover answers kept, after which nothing is sent again.
/// A refusal or silence is tried a day later (<see cref="HardcoverHandoverPlan"/>), never in a loop. The passphrase
/// is never logged: the lines name the contract and the outcome only.
/// </summary>
public static class HardcoverHandover
{
    private const string Contract = "vault-handover";
    private const string PrefsName = "hardcover-handover";
    private const string KeptKey = "kept";
    private const string LastTriedKey = "last-tried";

    /// <summary>Sends when <see cref="HardcoverHandoverPlan.Due"/> says so; cheap otherwise (one preferences read).</summary>
    public static void Offer(Context context)
    {
        var app = context.ApplicationContext ?? context;
        var prefs = app.GetSharedPreferences(PrefsName, FileCreationMode.Private)!;
        var lastTicks = prefs.GetLong(LastTriedKey, 0);
        var before = ContractCourier.Before(app, HardcoverContract.Package, HardcoverContract.VaultHandoverPermission);
        var facts = new HandoverFacts(
            HardcoverInstalled: before != ContractSendOutcome.ReceiverAbsent,
            Kept: prefs.GetBoolean(KeptKey, false),
            HasPassphrase: VaultPassphraseStore.IsSet,
            LastTried: lastTicks == 0 ? null : new DateTimeOffset(lastTicks, TimeSpan.Zero));
        var now = DateTimeOffset.UtcNow;
        if (!HardcoverHandoverPlan.Due(facts, now))
        {
            return;
        }

        prefs.Edit()!.PutLong(LastTriedKey, now.UtcTicks)!.Apply();
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return;
        }

        try
        {
            var intent = new Intent(HardcoverContract.VaultHandoverAction);
            intent.SetComponent(new ComponentName(HardcoverContract.Package, HardcoverContract.VaultHandoverReceiver));
            intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
            intent.PutExtra(HardcoverContract.PassphraseExtra, VaultPassphraseStore.Passphrase);
            app.SendOrderedBroadcast(intent, HardcoverContract.VaultHandoverPermission, new Answer(prefs), null,
                (Result)HardcoverContract.ResultRefused, null, null);
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
        }
        catch (Exception e)
        {
            // The type name only: a message can carry the payload.
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Failed, e.GetType().Name));
        }
    }

    private sealed class Answer(ISharedPreferences prefs) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            var code = (int)ResultCode;
            if (HardcoverHandoverPlan.Kept(code))
            {
                prefs.Edit()!.PutBoolean(KeptKey, true)!.Apply();
            }
            HeadLog.Info(LogSources.Contract(Contract), HardcoverHandoverPlan.Line(code));
        }
    }
}
