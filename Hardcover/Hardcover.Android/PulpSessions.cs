using Android.Content;
using Codex.Ui;
using Hardcover.Domain.Apps;
using Storyworthtelling.Diagnostics;

namespace Hardcover;

/// <summary>
/// The one reading Hardcover sends Pulp itself: a locked session's closing reading for a title that was replaced
/// (D288), which Flyleaf used to send ahead of the replacing one. Same contract as Flyleaf's relay.
/// </summary>
internal static class PulpSessions
{
    private const string Contract = "playback-sessions";

    public static void Send(Context context, PlaybackSessionReading reading)
    {
        var before = ContractCourier.Before(context, PlaybackSessionHandoff.Package, PlaybackSessionHandoff.Permission);
        if (before != ContractSendOutcome.Sent)
        {
            HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, before));
            return;
        }
        var intent = new Intent(PlaybackSessionHandoff.Action);
        intent.SetComponent(new ComponentName(PlaybackSessionHandoff.Package, PlaybackSessionHandoff.Receiver));
        intent.PutExtra(ContractBroadcast.VersionExtra, ContractBroadcast.Version);
        intent.PutExtra(PlaybackSessionHandoff.SessionExtra, PlaybackSessionCodec.Encode(reading));
        context.SendBroadcast(intent, PlaybackSessionHandoff.Permission);
        HeadLog.Info(LogSources.Contract(Contract), ContractBroadcast.SendLine(Contract, ContractSendOutcome.Sent));
    }
}
