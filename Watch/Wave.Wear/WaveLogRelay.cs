using Android.Content;
using Watch.Domain;
using Watch.Domain.Wave.Logs;

namespace Wave.Wear;

/// <summary>
/// The wrist's log, relayed to Score (P14 C4, the owner's request): the owner won't run adb, so the weekly loop has to see the
/// watch through Score's log. Only when the wrist is already talking to Score and the phone is near over Bluetooth, one batch
/// at a time, one send per call, bounded like every send; a batch that doesn't land is counted as dropped and never sent again,
/// so there is no retry and no loop. The lines are Wave's own (<see cref="WaveLog"/>); Score checks them again before writing.
/// </summary>
internal static class WaveLogRelay
{
    private static int sending;

    /// <summary>Sends the oldest held lines when the phone is near and nothing is already on its way. Never on the main thread.</summary>
    public static async Task Send(Context context, WaveReach reach)
    {
        if (!reach.Near || Interlocked.Exchange(ref sending, 1) == 1)
        {
            return;
        }
        try
        {
            if (WaveSession.Logs.Take(WaveSession.NewAct()) is not { } batch)
            {
                return;
            }
            if (await WaveSession.Link.TellAsync(context, WatchIdentity.WaveLogPath, WristLogCodec.Encode(batch)) is not null)
            {
                WaveSession.Logs.Lost(batch);
            }
        }
        finally
        {
            Interlocked.Exchange(ref sending, 0);
        }
    }
}
