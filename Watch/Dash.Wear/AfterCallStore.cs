using Android.Content;
using Watch.Domain;
using Watch.Domain.Dash;
using CallState = Watch.Domain.Dash.CallState;

namespace Dash.Wear;

/// <summary>
/// The call note's waiting end, for the process and across a restart (the fix round, finding 4). The receiver hears the
/// call state in a process that may die before Dash is next opened, so every change to <see cref="AfterCall"/> is written
/// through, at once (<c>Commit</c>, not a write left for later), as its own record of a state word and moments
/// (<see cref="AfterCall.Record"/>): never who. Read once a process. Post's answer, which names the caller, is held in
/// memory only (<see cref="AfterCall.Answered"/>), so after a restart the wrist asks Post again.
/// </summary>
internal static class AfterCallStore
{
    private static readonly object Gate = new();
    private static AfterCall? calls;

    /// <summary>A call state the platform said at <paramref name="at"/>; the end it makes, if it ends a call.</summary>
    public static CallEnd? Heard(Context context, CallState state, DateTimeOffset at)
    {
        lock (Gate)
        {
            var end = Calls(context, at).Heard(state, at);
            Keep(context, at);
            return end;
        }
    }

    /// <summary>The call to ask about now, if one waits.</summary>
    public static CallEnd? Due(Context context, DateTimeOffset now)
    {
        lock (Gate)
        {
            return Calls(context, now).Due(now);
        }
    }

    /// <summary>Post's answer for the call, if it came while the screen was away.</summary>
    public static DashCall? AnswerFor(Context context, CallEnd end)
    {
        lock (Gate)
        {
            return Calls(context, end.Ended).AnswerFor(end);
        }
    }

    /// <summary>Post's answer, held in memory for the next time People waiting is in front; nothing is written.</summary>
    public static void Answered(Context context, CallEnd end, DashCall call)
    {
        lock (Gate)
        {
            Calls(context, end.Ended).Answered(end, call);
        }
    }

    /// <summary>The offer was made, or Post had no such call: it is not made again, here or after a restart.</summary>
    public static void Settle(Context context, CallEnd end)
    {
        lock (Gate)
        {
            var now = DateTimeOffset.UtcNow;
            Calls(context, now).Settle(end);
            Keep(context, now);
        }
    }

    private static AfterCall Calls(Context context, DateTimeOffset now) =>
        calls ??= AfterCall.From(Preferences(context).GetString(WatchIdentity.DashAfterCallKey, null), now);

    // Written whole and at once; a write the platform refuses leaves the end for this process alone, and says so.
    private static void Keep(Context context, DateTimeOffset now)
    {
        if (!Preferences(context).Edit()!.PutString(WatchIdentity.DashAfterCallKey, calls!.Record(now))!.Commit())
        {
            DashLog.Warn("DASH the call’s end couldn’t be kept; it waits only while Dash runs");
        }
    }

    private static ISharedPreferences Preferences(Context context) =>
        (context.ApplicationContext ?? context).GetSharedPreferences(WatchIdentity.DashAfterCallPreferences, FileCreationMode.Private)!;
}
