using Android.Content;
using Android.Content.PM;
using Watch.Domain;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>
/// Beat's end of <c>beat/tempo</c> (P14 D4, W-7.1.6, PC3): the beat a minute, told to Wave on the same watch by an explicit
/// broadcast to Wave's receiver under the contract's signature permission, carrying the integer <c>v</c> and the beat and
/// nothing else. A broadcast says nothing about where it went, so the courier checks first: Wave there, and the permission held.
/// The first telling of a session and every change of outcome are logged by the contract and the outcome, never the beat; the
/// count told is said once the session ends. On the main thread: a broadcast is handed over, not waited for.
/// </summary>
internal sealed class TempoCourier
{
    private TempoSendOutcome? lastSaid;

    /// <summary>Tells Wave the beat; true when it was handed over.</summary>
    public bool Tell(Context context, int beat)
    {
        var outcome = TempoCue.Before(Installed(context), context.CheckSelfPermission(WatchIdentity.BeatTempoPermission) == Permission.Granted);
        if (outcome != TempoSendOutcome.Sent)
        {
            Say(outcome);
            return false;
        }

        var intent = new Intent();
        intent.SetClassName(WatchIdentity.WavePackage, WatchIdentity.BeatTempoReceiverName);
        intent.SetAction(WatchIdentity.BeatTempoAction);
        intent.PutExtra(WatchIdentity.BeatTempoVersionExtra, TempoCue.Version);
        intent.PutExtra(WatchIdentity.BeatTempoBeatExtra, beat);
        try
        {
            context.SendBroadcast(intent, WatchIdentity.BeatTempoPermission);
        }
        catch (Exception failure)
        {
            if (lastSaid != TempoSendOutcome.Failed)
            {
                lastSaid = TempoSendOutcome.Failed;
                BeatLog.Warn(BeatLogLines.TempoNotSent(failure));
            }
            return false;
        }
        Say(TempoSendOutcome.Sent);
        return true;
    }

    // Said once per change of outcome, so a session's tellings every few seconds are one line, not hundreds.
    private void Say(TempoSendOutcome outcome)
    {
        if (lastSaid == outcome)
        {
            return;
        }
        lastSaid = outcome;
        if (outcome == TempoSendOutcome.Sent)
        {
            BeatLog.Info(BeatLogLines.TempoSent());
        }
        else
        {
            BeatLog.Info(BeatLogLines.TempoNotSent(outcome));
        }
    }

    private static bool Installed(Context context)
    {
        try
        {
            context.PackageManager!.GetPackageInfo(WatchIdentity.WavePackage, (PackageInfoFlags)0);
            return true;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return false;
        }
    }
}
