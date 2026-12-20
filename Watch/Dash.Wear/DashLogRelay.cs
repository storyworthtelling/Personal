using Android.Content;
using Watch.Domain;
using Watch.Domain.Dash.Logs;
using Watch.Domain.Wave.Logs;

namespace Dash.Wear;

/// <summary>
/// Dash's log, relayed to Post (Release 2, on Beat's and Wave's pattern): the owner won't run adb, so the weekly loop sees the
/// wrist through Post's log, where dictation, send and call back outcomes are counted. Every line <see cref="DashLog"/>
/// writes is also held here, in memory only (<see cref="WristLogRing"/>), never on disk. Whenever Dash has just heard from
/// the phone, at most one batch a minute (<see cref="RelayPace"/>) goes on its own path (<see cref="WatchIdentity.DashLogPath"/>),
/// and only to a phone near over Bluetooth. A batch that doesn't land is counted as dropped and never sent again; a line
/// about the relay's own send is never held. Post checks every line again before it writes one.
/// </summary>
internal static class DashLogRelay
{
    private static readonly AsyncLocal<bool> Telling = new();
    private static int sending;
    private static long lastSent = long.MinValue;

    /// <summary>The lines held for Post.</summary>
    public static WristLogRing Held { get; } = new WristLogRing();

    /// <summary>Whether a line is being written by the relay's own send, which is never held.</summary>
    public static bool Relaying => Telling.Value;

    /// <summary>Sends the oldest held lines when a batch is due and the phone is near. Never on the main thread.</summary>
    public static async Task Paced(Context context)
    {
        if (!Claim() || Interlocked.Exchange(ref sending, 1) == 1)
        {
            return;
        }
        Telling.Value = true;
        try
        {
            if (Held.Take("log-" + Guid.NewGuid().ToString("N")) is not { } batch)
            {
                return;
            }
            if (!await PostLink.Shared.TellNearAsync(context, WatchIdentity.DashLogPath, DashLogCodec.Encode(batch)))
            {
                Held.Lost(batch);
            }
        }
        finally
        {
            Telling.Value = false;
            Interlocked.Exchange(ref sending, 0);
        }
    }

    // One batch a minute at most, whoever asks: the first caller due claims the minute.
    private static bool Claim()
    {
        var now = DateTimeOffset.UtcNow;
        var last = Interlocked.Read(ref lastSent);
        if (!RelayPace.Due(Held.Count, last == long.MinValue ? null : new DateTimeOffset(last, TimeSpan.Zero), now))
        {
            return false;
        }
        return Interlocked.CompareExchange(ref lastSent, now.UtcTicks, last) == last;
    }
}
