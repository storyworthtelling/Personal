using Storyworthtelling.Diagnostics;
using Codex.Ui;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Codex.Domain.Apps;

namespace Flyleaf;

/// <summary>
/// Receives the set of streaming apps Pulp wants out of the tray (D8, D92) and persists it. Only a
/// well-formed list replaces the stored set; a missing or unreadable payload is ignored, so a bad
/// send never un-hides anything. The next shelf build (OnResume) reads the store.
/// </summary>
[BroadcastReceiver(
    Name = HiddenAppsHandoff.Receiver,
    Exported = true,
    Enabled = true,
    Permission = HiddenAppsHandoff.Permission)]
[IntentFilter([HiddenAppsHandoff.Action])]
public class HiddenAppsReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action != HiddenAppsHandoff.Action)
        {
            return;
        }

        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        HeadLog.Info(LogSources.Contract("hidden-apps"), ContractBroadcast.ReceiptLine("hidden-apps", version));
        if (!ContractBroadcast.Accepts(version))
        {
            return; // a newer Pulp may mean something else by the list; the stored set is unchanged
        }

        var text = intent.GetStringExtra(HiddenAppsHandoff.PackagesExtra);
        if (!HiddenAppsCodec.TryDecode(text, out var hidden))
        {
            Android.Util.Log.Warn("Flyleaf", "Hidden-apps broadcast carried no readable list; the stored set is unchanged.");
            return;
        }

        // The shelf hides them (Flyleaf's), and the locked hand-off reads them (Hardcover's once it holds the lockdown).
        new HiddenAppsStore(context).Save(hidden);
        PulpForward.Forward(this, context, intent, PulpHandoff.HiddenApps);
    }
}
