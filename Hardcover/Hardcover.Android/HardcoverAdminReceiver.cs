using Android.App;
using Android.App.Admin;
using Android.Content;
using Android.OS;
using Codex.Ui;
using Hardcover.Domain;

namespace Hardcover;

/// <summary>
/// Hardcover's device admin, the one ownership is transferred to (plan §6.1, H2). It declares transfer support in
/// <c>device_admin.xml</c>; Android refuses a transfer to an admin without it. In release 2 nothing transfers, and
/// every policy entry is passive until Hardcover is the owner.
/// </summary>
[BroadcastReceiver(
    Name = HardcoverIdentity.AdminReceiverName,
    Permission = "android.permission.BIND_DEVICE_ADMIN",
    Exported = true)]
[MetaData("android.app.device_admin", Resource = "@xml/device_admin")]
[IntentFilter(["android.app.action.DEVICE_ADMIN_ENABLED"])]
public class HardcoverAdminReceiver : DeviceAdminReceiver
{
    // Set as owner by adb after a factory reset (the fallback, R3): the same take-over as a transfer.
    public override void OnEnabled(Context context, Intent intent)
    {
        base.OnEnabled(context, intent);
        TakeOver(context, "enabled");
    }

    // Nothing the transfer carried is trusted (R2): the whole plan is applied again from the lockdown Hardcover chose.
    public override void OnTransferOwnershipComplete(Context context, PersistableBundle? bundle)
    {
        base.OnTransferOwnershipComplete(context, bundle);
        HeadLog.Info("HardcoverPolicy", "TRANSFER received device ownership");
        TakeOver(context, "transfer");
    }

    /// <summary>
    /// Plan §6.2: mark active, apply the whole plan at once (debugging locked in it, H45), read the file again and write
    /// it back as the owner, and start the watchers and workers. The pass runs off the receiver's thread.
    /// </summary>
    private void TakeOver(Context context, string how)
    {
        var app = context.ApplicationContext ?? context;
        if (!PolicyManager.IsDeviceOwner(app))
        {
            return;
        }
        new HardcoverState(app).Active = true;
        var pending = GoAsync();
        Task.Run(async () =>
        {
            try
            {
                PolicyManager.ApplyCurrentPolicy(app);
                await LockdownReader.ReadAsync(app, CancellationToken.None);
                PolicyManager.ApplyCurrentPolicy(app); // writes the file back too (LockdownKeeper)
                HardcoverApplication.StartOwnerWork(app);
                HeadLog.Info("HardcoverPolicy", $"TAKEOVER done ({how})");
            }
            catch (Exception e)
            {
                HeadLog.Warn("HardcoverPolicy", $"TAKEOVER incomplete ({how}); the next pass tries again", e);
            }
            finally
            {
                pending?.Finish();
            }
        });
    }
}
