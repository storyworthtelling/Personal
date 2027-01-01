using Android.App;
using Android.Content;
using Codex.Ui;
using Hardcover.Domain;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// The ring relay (H16, §6.5, owner's ruling: relay first). Flyleaf keeps the answer screen, but once it is no longer
/// the device owner Android 14+ won't let it start an activity from the background. It hands Hardcover a
/// PendingIntent for the screen, and Hardcover, the owner, sends it with its own exemption. The result code says
/// whether it was sent, so Flyleaf can fall back to its full-screen notification. Logs carry the outcome only.
/// </summary>
[BroadcastReceiver(
    Name = HardcoverIdentity.RingReceiverName,
    Permission = HardcoverContract.RelayRingPermission,
    Exported = true)]
[IntentFilter([HardcoverContract.RingAction])]
public class RingReceiver : BroadcastReceiver
{
    private const string Contract = "ring";

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }
        var version = ContractBroadcast.ReadVersion(intent.GetIntExtra(ContractBroadcast.VersionExtra, 0));
        if (!ContractBroadcast.Accepts(version))
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.ReceiptLine(Contract, version));
            Answer(false);
            return;
        }
        var app = context.ApplicationContext ?? context;
        if (!PolicyManager.IsDeviceOwner(app))
        {
            HeadLog.Info(LogSources.Contract(Contract), "RING relay: not owner");
            Answer(false);
            return;
        }
        var ring = OperatingSystem.IsAndroidVersionAtLeast(33)
            ? (PendingIntent?)intent.GetParcelableExtra(HardcoverContract.RingExtra, Java.Lang.Class.FromType(typeof(PendingIntent)))
            : (PendingIntent?)intent.GetParcelableExtra(HardcoverContract.RingExtra);
        // Only Flyleaf's own screen is ever started this way: a PendingIntent from anyone else is refused.
        if (ring is null || ring.CreatorPackage != SuiteApps.FlyleafPackage)
        {
            HeadLog.Warn(LogSources.Contract(Contract), "RING relay refused: not Flyleaf’s");
            Answer(false);
            return;
        }
        try
        {
            ring.Send(app, 0, null, null, null, null, BackgroundStart.OptIn(ActivityOptions.MakeBasic()!).ToBundle());
            HeadLog.Info(LogSources.Contract(Contract), "RING relay: sent");
            Answer(true);
        }
        catch (PendingIntent.CanceledException)
        {
            HeadLog.Info(LogSources.Contract(Contract), "RING relay: the call had already gone");
            Answer(false);
        }
    }

    private void Answer(bool sent)
    {
        if (IsOrderedBroadcast)
        {
            ResultCode = sent ? Result.Ok : Result.Canceled;
        }
    }
}
