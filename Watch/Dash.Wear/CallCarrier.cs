using Android.Content;
using Watch.Domain.Dash;

namespace Dash.Wear;

/// <summary>
/// Asks Post which call the wrist heard end (P14 B7, W-5.1.5), on the pool, with when it heard it begin (the fix round,
/// finding 2), and keeps Post's answer there (finding 4): one that lands after People waiting has gone, or while it is
/// away, waits in memory for the screen to be in front again, rather than being dropped with it.
/// </summary>
internal static class CallCarrier
{
    public static async Task<DashReply> AskAsync(Context context, CallEnd end)
    {
        var reply = await PostLink.Shared.AskAsync(context, new DashCallAsk(end.Ended) { Began = end.Began });
        if (reply.Answer is DashCall call)
        {
            AfterCallStore.Answered(context, end, call);
        }
        return reply;
    }
}
