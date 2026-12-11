using Android.Content;
using Android.Gms.Wearable;
using Codex.Ui;
using Watch.Domain.Beat;

namespace Constitution.Beat;

/// <summary>
/// The one way Constitution sends the wrist anything (P14 D2): once, to the node that asked, waited for at most the wait it is given.
/// It takes an answer by its type, today's workout, the word kept or tonight's dinner hour (release E fix round), and encodes it here,
/// so the only bytes that leave are those three messages' (whose types <c>BodyStaysHomeTests</c> walks: no Body value, the zone
/// limits the one named exception). A send that
/// does not land throws; the carrier counts it and drops it. Play services goes on with a call it stopped waiting for, and what that
/// call throws later is read, not lost.
/// </summary>
internal static class BeatSend
{
    private const string Tag = "Beat";  // not copy: a log tag

    public static Task OnceAsync(Context context, string node, BeatToday answer, TimeSpan wait) => SendAsync(context, node, answer, wait);

    public static Task OnceAsync(Context context, string node, SessionKept answer, TimeSpan wait) => SendAsync(context, node, answer, wait);

    public static Task OnceAsync(Context context, string node, DinnerTonight answer, TimeSpan wait) => SendAsync(context, node, answer, wait);

    private static async Task SendAsync(Context context, string node, BeatMessage answer, TimeSpan wait)
    {
        var call = WearableClass.GetMessageClient(context).SendMessageAsync(node, answer.Path, BeatCodec.Encode(answer));
        try
        {
            await call.WaitAsync(wait);
        }
        catch (TimeoutException)
        {
            Observe(call);
            throw;
        }
    }

    private static void Observe(Task abandoned) =>
        abandoned.ContinueWith(
            static task => HeadLog.Quiet(Tag, "BEAT an answer to the wrist it stopped waiting for later failed", task.Exception!.InnerException ?? task.Exception),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
