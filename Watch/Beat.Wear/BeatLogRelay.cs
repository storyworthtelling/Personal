using Android.Content;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Beat.Logs;
using Watch.Domain.Wave.Logs;

namespace Beat.Wear;

/// <summary>
/// Beat's log, relayed to Constitution (P14 release D fix round, part 2, on Wave's pattern): the owner won't run adb, so the
/// weekly loop sees the wrist through Constitution's log. Every line <see cref="BeatLog"/> writes is also held here, in memory
/// only (<see cref="WristLogRing"/>), never on disk. Whenever Beat is already talking to the phone (Today's ask, a hand-back, the
/// phone coming near), at most one batch a minute (<see cref="RelayPace"/>) goes on its own path
/// (<see cref="WatchIdentity.BeatLogPath"/>), and only when the phone is near over Bluetooth. A batch that doesn't land is counted
/// as dropped and never sent again, so there is no retry and no loop; a line about the relay's own send is never held.
/// Constitution checks every line again before it writes one.
/// </summary>
internal static class BeatLogRelay
{
    private static readonly AsyncLocal<bool> Telling = new();
    private static int sending;
    private static long lastSent = long.MinValue;

    /// <summary>The lines held for Constitution.</summary>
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
            if (Held.Take(SessionRecord.NewId(Guid.NewGuid())) is not { } batch)
            {
                return;
            }
            if (await ConstitutionLink.TellNearAsync(context, WatchIdentity.BeatLogPath, BeatLogCodec.Encode(batch)) is not null)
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
