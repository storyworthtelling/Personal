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
        if (PolicyManager.IsDeviceOwner(this))
        {
            StartOwnerWork(this);
        }
    }

    /// <summary>
    /// What runs in the owner's process (release 3): a lock-task session a dead process left behind is undone first
    /// (D297), a timed release a reboot cut short gets its alarm back, and the hotspot gate listens while the process
    /// lives. Flyleaf's news wakes Hardcover for everything else. Safe to call more than once.
    /// </summary>
    public static void StartOwnerWork(Android.Content.Context context)
    {
        var app = context.ApplicationContext ?? context;
        if (Interlocked.Exchange(ref started, 1) == 1)
        {
            return;
        }
        LockedSessionController.EndStaleAtStart(app);
        TimedReleaseController.OnProcessStart(app);
        HotspotWatch.Start(app);
        PlayRatings.RefreshInBackground(app);
    }

    private static int started;
}
