using Android.Content;
using Android.Gms.Wearable;
using Codex.Ui;

namespace Score;

/// <summary>
/// The one way Score sends the wrist anything (P14 C1, C2): once, to the node that asked, waited for at most the wait it
/// is given; a send that does not land throws, and the carrier that sent it counts it and drops it, never queuing or trying
/// again. Play services goes on with a call it stopped waiting for, and what that call throws later is read, not lost.
/// </summary>
internal static class WristSend
{
    private const string Tag = "Wave";  // not copy: a log tag

    public static Task OnceAsync(Context context, string node, string path, byte[] bytes, TimeSpan wait) =>
        BoundedAsync(WearableClass.GetMessageClient(context).SendMessageAsync(node, path, bytes), wait);

    // A Data Layer call waited for at most its own wait.
    private static async Task BoundedAsync<T>(Task<T> call, TimeSpan wait)
    {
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
            static task => HeadLog.Quiet(Tag, "WAVE an answer to the wrist it stopped waiting for later failed", task.Exception!.InnerException ?? task.Exception),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
