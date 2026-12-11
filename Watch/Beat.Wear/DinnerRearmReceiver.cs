using Android.App;
using Android.Content;
using Watch.Domain;

namespace Beat.Wear;

/// <summary>
/// The dinner check after a restart or an update (release E fix round): an alarm outlives neither, so the system's boot and
/// package-replaced broadcasts (both protected: only the system sends them) run the same check with nothing carried. It asks the
/// phone; an answer sets the next check, no answer sets nothing, and Today's next answer sets it as before. Nothing about the hour is
/// written down. Built, device check pending.
/// </summary>
[BroadcastReceiver(Name = WatchIdentity.BeatDinnerRearmReceiverName, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced])]
public sealed class DinnerRearmReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent?.Action is not (Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced))
        {
            return;
        }

        if (intent.Action == Intent.ActionBootCompleted)
        {
            BeatLog.Info("BEAT the dinner check comes back after a restart");
        }
        else
        {
            BeatLog.Info("BEAT the dinner check comes back after an update");
        }
        var app = context.ApplicationContext ?? context;
        var pending = GoAsync();
        Screens.Unwatched(Task.Run(async () =>
        {
            try
            {
                await DinnerCheck.RunAsync(app, carried: null);
            }
            finally
            {
                pending?.Finish();
            }
        }));
    }
}
