using Android.App;
using Android.Content;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// The dinner hour's alarm (P14 E2, W-9.1.3, A28). At the time <see cref="DinnerCard"/> chose, the alarm reaches this receiver, which
/// runs <see cref="DinnerCheck"/> with the hour the alarm carried (asking Constitution on <c>beat/dinner</c> since the release E fix
/// round), bounded by <see cref="BeatWaits.DinnerCheck"/>, off the main thread, inside the receiver's short life (<c>GoAsync</c>). A
/// tap on the card reaches here too and only lets it go.
/// Built, device check pending.
/// </summary>
[BroadcastReceiver(Name = WatchIdentity.BeatDinnerReceiverName, Exported = false)]
public sealed class DinnerCheckReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context is null || intent is null)
        {
            return;
        }

        if (intent.Action == WatchIdentity.BeatDinnerTapAction)
        {
            // The card goes by itself (auto-cancel); the tap is counted for the weekly log, and nothing opens.
            BeatLog.Info("BEAT the eating-out card was tapped");
            return;
        }

        if (intent.Action != WatchIdentity.BeatDinnerCheckAction)
        {
            return;
        }

        var app = context.ApplicationContext ?? context;
        var carried = DinnerAlarm.Carried(intent);
        var pending = GoAsync();
        Screens.Unwatched(Task.Run(async () =>
        {
            try
            {
                await DinnerCheck.RunAsync(app, carried);
            }
            finally
            {
                pending?.Finish();
            }
        }));
    }
}
