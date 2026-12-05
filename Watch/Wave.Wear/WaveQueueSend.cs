using Android.Content;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>
/// A queue edit made on the wrist (P14 C4, W-6.1.4): held at once (<see cref="HeldPlayback.Edited"/>), the watch's player
/// told what is next, then sent to Score on <c>wave/queue</c> as any queue is, and Score's merged copy held in turn. A phone
/// out of reach changes nothing on the wrist: the edit is held, a revision past the one Score has, and goes with the next queue
/// the player sends. Off the main thread.
/// </summary>
internal static class WaveQueueSend
{
    public static async Task SendAsync(Context context, WaveQueue edit)
    {
        var held = WaveSession.Playback.Edited(edit);
        await WristStarter.OnMainAsync(() => WavePlayerService.Current?.QueueChanged(held.Medium));
        if ((await WaveSession.Link.AskAsync(context, held)).Answer is WaveQueue merged)
        {
            WaveSession.Playback.Heard(merged);
        }
    }

    /// <summary>What plays now in <paramref name="medium"/>'s queue, on the watch or else the phone, or null.</summary>
    public static string? Playing(WaveMedium medium)
    {
        if (WavePlayerService.Current?.Now() is { } here && here.Medium == medium)
        {
            return here.Item;
        }
        return WaveSession.Playback.Phone(DateTimeOffset.UtcNow).Now is { } phone && phone.Medium == medium ? phone.Item : null;
    }
}
