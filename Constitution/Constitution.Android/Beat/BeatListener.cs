using Android.App;
using Android.Gms.Wearable;
using Android.OS;
using Codex.Ui;
using Constitution.Domain;
using Constitution.Infrastructure.Beat;
using Watch.Domain;
using Watch.Domain.Updates;

namespace Constitution.Beat;

/// <summary>
/// Constitution's ear for Beat on the watch (P14 D2): Play services binds it for a message on <c>beat/today</c> or <c>beat/session</c>,
/// sent by Beat, which carries Constitution's package and signature. Each message is taken off Play services' thread and waited for
/// here, so the service and its process stay while it is answered, and never past its turn (<see cref="BeatReplies.TurnWait"/>).
/// Everything it does is <see cref="BeatCarrier"/>'s. Built, device check pending.
/// </summary>
[Service(Name = ConstitutionIdentity.BeatListenerName, Exported = true)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatTodayPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatSessionPath)]
public sealed class BeatListener : WearableListenerService
{
    private const string Tag = "Beat";  // not copy: a log tag

    public override void OnMessageReceived(IMessageEvent messageEvent)
    {
        var path = messageEvent.Path;
        if (path is null || !WatchIdentity.BeatPaths.Contains(path, StringComparer.Ordinal))
        {
            return;
        }

        var context = ApplicationContext ?? this;
        var bytes = messageEvent.GetData();
        var node = messageEvent.SourceNodeId;
        var deadline = new RunDeadline(DateTimeOffset.UtcNow + BeatReplies.TurnWait);
        var turn = Task.Run(() => BeatCarrier.TakeAsync(context, path, node, bytes, deadline));
        if (Looper.MainLooper?.IsCurrentThread == true)
        {
            // Play services calls a listener on a thread of its own; were it ever the main one, the turn runs on its own.
            return;
        }

        if (!turn.Wait(BeatReplies.TurnWait))
        {
            HeadLog.Warn(Tag, "BEAT a message from the wrist ran past its turn; it finishes on its own");
        }
    }
}
