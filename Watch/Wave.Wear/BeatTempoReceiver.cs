using Android.App;
using Android.Content;
using Android.OS;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Updates;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>
/// Wave's end of <c>beat/tempo</c> (P14 D4, W-7.1.6, PC3): Beat on the same watch tells the beat a minute every few seconds of
/// a session. An explicit component under its frozen name, guarded by the contract's signature permission, so only an app of
/// the suite's signature can reach it. It reads <c>v</c> first and refuses a newer one before the beat; a beat that isn't one is
/// refused too. A good beat is kept, on the clock since boot, for the player (<see cref="WaveSession.BeatCue"/>), which follows
/// it while it is fresh. What was heard is logged by the contract, the outcome and a count said at 1, 10, 100 … (<see
/// cref="CueTally"/>), never the beat. The manifest receiver may start Wave's process during a workout; it does nothing else.
/// </summary>
[BroadcastReceiver(Name = WatchIdentity.BeatTempoReceiverName, Exported = true, Enabled = true, Permission = WatchIdentity.BeatTempoPermission)]
[IntentFilter([WatchIdentity.BeatTempoAction])]
public sealed class BeatTempoReceiver : BroadcastReceiver
{
    // Receivers run on the main thread, one at a time, so the tally needs no lock.
    private static readonly CueTally Tally = new();

    public override void OnReceive(Context? context, Intent? intent)
    {
        if (intent is null)
        {
            return;
        }
        var read = TempoCue.Read(intent.GetIntExtra(WatchIdentity.BeatTempoVersionExtra, 0), intent.GetIntExtra(WatchIdentity.BeatTempoBeatExtra, TempoCue.Missing));
        var count = Tally.Heard(read.Refusal);
        if (count > 0)
        {
            if (read.Accepted)
            {
                WaveLog.Info(WaveLogLines.BeatTempo(read, count));
            }
            else
            {
                WaveLog.Warn(WaveLogLines.BeatTempo(read, count));
            }
        }
        if (read.Message is { } cue)
        {
            WaveSession.BeatCue = new HeldCue(cue.Beat, TimeSpan.FromTicks(SystemClock.ElapsedRealtimeNanos() / 100));
        }
    }
}
