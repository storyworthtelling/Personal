using Android.App;
using Android.App.Admin;
using Android.Content;
using Android.OS;
using Codex.Ui;

namespace Flyleaf;

[BroadcastReceiver(
    Name = "com.storyworthtelling.focusphone.launcher.FocusDeviceAdminReceiver",
    Permission = "android.permission.BIND_DEVICE_ADMIN",
    Exported = true)]
[MetaData("android.app.device_admin", Resource = "@xml/device_admin")]
[IntentFilter(["android.app.action.DEVICE_ADMIN_ENABLED"])]
public class FocusDeviceAdminReceiver : DeviceAdminReceiver
{
    public override void OnEnabled(Context context, Intent intent)
    {
        base.OnEnabled(context, intent);
        // Provisioning step: once this app becomes device owner via
        // `adb shell dpm set-device-owner`, apply the lockdown policy.
        PolicyManager.ApplyCurrentPolicy(context);
    }

    // Device ownership handed (back) to Flyleaf by another admin — the Hardcover move undone. Nothing the transfer
    // carried is trusted: the whole policy is applied again from Flyleaf's own stores.
    public override void OnTransferOwnershipComplete(Context context, PersistableBundle? bundle)
    {
        base.OnTransferOwnershipComplete(context, bundle);
        HeadLog.Info("FlyleafPolicy", "TRANSFER received device ownership");
        PolicyManager.ApplyCurrentPolicy(context);
    }
}
