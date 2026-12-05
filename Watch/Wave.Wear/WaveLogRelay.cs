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
    private static long lastAlongside = long.MinValue;

    /// <summary>
    /// The player's own talk with Score carries the log too (P14 C5, the gap C4 left): after a position report or a batch of
    /// plays, at most one batch a minute and only with lines held (<see cref="RelayPace"/>), asking where the phone is once and
    /// sending once. One call, one send; nothing is retried, and nothing is written down.
    /// </summary>
    public static async Task Alongside(Context context)
    {
        if (Claim())
        {
            await Send(context, await WaveSession.Link.ReachAsync(context));
        }
    }

    /// <summary>
    /// The screens' own ask (Now playing every few seconds, the tile when drawn) carries the log on the same pace as the
    /// player's talk (the release C fix round, finding 8), with the reach the ask already found.
    /// </summary>
    public static async Task Paced(Context context, WaveReach reach)
    {
        if (reach.Near && Claim())
        {
            await Send(context, reach);
        }
    }

    // One batch a minute at most, whoever asks: the first caller due claims the minute.
    private static bool Claim()
    {
        var now = DateTimeOffset.UtcNow;
        var last = Interlocked.Read(ref lastAlongside);
        if (!RelayPace.Due(WaveSession.Logs.Count, last == long.MinValue ? null : new DateTimeOffset(last, TimeSpan.Zero), now))
        {
            return false;
        }
        return Interlocked.CompareExchange(ref lastAlongside, now.UtcTicks, last) == last;
    }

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
