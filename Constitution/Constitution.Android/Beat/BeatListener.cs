using Android.App;
using Android.Gms.Wearable;
using Android.OS;
using Codex.Ui;
using Constitution.Domain;
using Constitution.Infrastructure.Beat;
using Storyworthtelling.Diagnostics;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Constitution.Beat;

/// <summary>
/// Constitution's ear for Beat on the watch (P14 D2): Play services binds it for a message on <c>beat/today</c>, <c>beat/session</c>
/// or (release E fix round) <c>beat/dinner</c>,
/// sent by Beat, which carries Constitution's package and signature. Each message is taken off Play services' thread and waited for
/// here, so the service and its process stay while it is answered, and never past its turn (<see cref="BeatReplies.TurnWait"/>).
/// Everything it does is <see cref="BeatCarrier"/>'s. Since the release D fix round, part 2, it also hears Beat's own log on
/// <c>beat/log</c>, written into Constitution's log through <see cref="BeatWristLogs"/> and never answered. Built, device check
/// pending.
/// </summary>
[Service(Name = ConstitutionIdentity.BeatListenerName, Exported = true)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatTodayPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatSessionPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatDinnerPath)]
[IntentFilter([MessageClient.ActionMessageReceived], DataScheme = "wear", DataHost = "*", DataPath = WatchIdentity.BeatLogPath)]
public sealed class BeatListener : WearableListenerService
{
    private const string Tag = "Beat";  // not copy: a log tag

    public override void OnMessageReceived(IMessageEvent messageEvent)
    {
        var path = messageEvent.Path;
        if (string.Equals(path, WatchIdentity.BeatLogPath, StringComparison.Ordinal))
        {
            BeatWristLogs.Write(messageEvent.GetData());
            return;
        }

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

/// <summary>
/// Beat's own log, relayed (P14 release D fix round, part 2, Wave's pattern): each batch through <see cref="BeatLogIntake"/>,
/// which refuses a newer or malformed batch and drops any line shaped like an address, a token, an id or a Body reading, and each
/// kept line written into Constitution's own log under <see cref="LogSources.Beat"/>, so it rides the outbox to the weekly loop.
/// Nothing is answered.
/// </summary>
internal static class BeatWristLogs
{
    public static void Write(byte[]? bytes)
    {
        var taken = BeatLogIntake.Take(bytes);
        if (taken.Refusal != ContractRefusal.None)
        {
            HeadLog.Warn(LogSources.Beat, BeatLogIntake.Refused(taken.Refusal));
            return;
        }
        foreach (var line in taken.Lines)
        {
            if (line.Level == WristLevel.Warn)
            {
                HeadLog.Warn(LogSources.Beat, BeatLogIntake.Line(line));
            }
            else
            {
                HeadLog.Info(LogSources.Beat, BeatLogIntake.Line(line));
            }
        }
        if (taken.DroppedOnWrist > 0 || taken.Refused > 0)
        {
            HeadLog.Warn(LogSources.Beat, BeatLogIntake.Lost(taken.DroppedOnWrist, taken.Refused));
        }
    }
}
