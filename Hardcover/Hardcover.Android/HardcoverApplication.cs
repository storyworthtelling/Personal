using Android.App;
using Android.Runtime;
using Codex.Ui;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Hardcover.Domain.Diagnostics;

namespace Hardcover;

/// <summary>
/// Hardcover's process (Hardcover/HARDCOVER-PLAN.md). The log loop first (H39), then its workers. No backup (the
/// vault passphrase it keeps must never reach Google's cloud backup, R5), and no launcher entry (H4): Flyleaf opens it.
/// </summary>
[Application(
    Name = HardcoverIdentity.ApplicationName,
    Label = "Hardcover",
    Icon = "@mipmap/appicon",
    RoundIcon = "@mipmap/appicon_round",
    AllowBackup = false)]
public class HardcoverApplication : Application
{
    public HardcoverApplication(IntPtr handle, JniHandleOwnership ownership) : base(handle, ownership)
    {
    }

    public override void OnCreate()
    {
        base.OnCreate();
        HeadDiagnostics.Install(this, new HeadSetup(
            "Hardcover", "hardcover", HardcoverKeyActions.SendLogsNow,
            new VoiceGoogleAccount().GetAccessToken, () => VoiceGoogleAccount.IsSignedIn));
        PolicyWorker.Schedule(this);
        UpdateWorker.Schedule(this);
    }
}
