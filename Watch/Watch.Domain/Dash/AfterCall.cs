using System.Globalization;

namespace Watch.Domain.Dash;

/// <summary>The platform's word for the watch's call state (<c>TelephonyManager</c>'s idle, ringing, off hook).</summary>
public enum CallState
{
    Idle,
    Ringing,
    OffHook,
}

/// <summary>
/// A call the watch heard end (P14 B7, W-5.1.5): when it went idle, and when it went off hook if this process heard that
/// (a process can die during a long call). Nothing about who it was: the watch's own Phone app had the call.
/// </summary>
public sealed record CallEnd(DateTimeOffset Ended, DateTimeOffset? Began)
{
    /// <summary>From off hook to idle, as the wrist heard it; null when it did not hear the call begin.</summary>
    public TimeSpan? Length => Began is { } began && Ended > began ? Ended - began : null;
}

/// <summary>
/// The call note after a system call (W-5.1.5, A13; mock: After the call). The watch's own Phone app rings and carries
/// the call (A59), so Dash learns only what the platform tells any app holding READ_PHONE_STATE: the call state going off
/// hook and then idle. No number, no name: those are Post's, asked for by the moment the call ended
/// (<see cref="DashCallAsk"/>), and the watch never reads a number of its own.
///
/// <para>A call ends when the state goes idle after off hook, or when a process that heard nothing before hears idle (it
/// was born after the call began, the one before it having died during the call). A ring that stops without going off
/// hook was a call nobody was on. The end waits for the next time Dash opens, kept across a restart as moments alone
/// (<see cref="Record"/>, the fix round): Android does not let an app open a screen from the background, so Dash asks
/// then, once, within <see cref="OfferFor"/>, and Post's answer waits in memory until the screen is in front. One offer
/// at a time, as the phone keeps one: a newer call takes its place.</para>
/// </summary>
public sealed class AfterCall
{
    /// <summary>How long a call's end is worth a note on the wrist. Chosen, not measured.</summary>
    public static readonly TimeSpan OfferFor = TimeSpan.FromMinutes(30);

    private readonly object gate = new();
    private CallState? last;
    private DateTimeOffset? offHookAt;
    private CallEnd? offer;
    private DashCall? answer;

    /// <summary>A call state the platform said at <paramref name="at"/>; the end it makes, if it ends a call.</summary>
    public CallEnd? Heard(CallState state, DateTimeOffset at)
    {
        lock (gate)
        {
            var before = last;
            last = state;
            switch (state)
            {
                case CallState.OffHook:
                    // Call waiting or a held call can say off hook again; the call began at the first.
                    offHookAt ??= at;
                    return null;
                case CallState.Ringing:
                    if (before != CallState.OffHook)
                    {
                        offHookAt = null;
                    }
                    return null;
                default:
                    var began = offHookAt;
                    offHookAt = null;
                    if (before is CallState.Idle or CallState.Ringing)
                    {
                        // Idle again, or a ring nobody answered: no call ended.
                        return null;
                    }
                    offer = new CallEnd(at, began);
                    answer = null;
                    return offer;
            }
        }
    }

    /// <summary>The call to ask about now: the last one that ended, if it is not settled and not too long ago.</summary>
    public CallEnd? Due(DateTimeOffset now)
    {
        lock (gate)
        {
            return offer is { } end && now - end.Ended <= OfferFor ? end : null;
        }
    }

    /// <summary>The offer was made, or there was nothing to note: it is not made again. A newer one stands.</summary>
    public void Settle(CallEnd end)
    {
        lock (gate)
        {
            if (offer == end)
            {
                offer = null;
                answer = null;
            }
        }
    }

    /// <summary>
    /// How long the call was, for "6 min, just now": the phone's log when it has the talk (the wrist's own timing runs from
    /// off hook, which for a call placed includes the ring), else what the wrist heard; null when neither knows.
    /// </summary>
    public static TimeSpan? LengthOf(DashCall call, CallEnd end) =>
        call.Length is { } logged && logged > TimeSpan.Zero ? logged : end.Length;

    /// <summary>
    /// What the head keeps across a restart (the fix round, finding 4): the last call state, when this call went off hook,
    /// and the end waiting for a note, as one line of a state word and moments; never who, and never Post's answer, which
    /// names the caller. The end is kept for <see cref="OfferFor"/>, a call under way for at most
    /// <see cref="DashLimits.CallLength"/>.
    /// </summary>
    public string Record(DateTimeOffset now)
    {
        lock (gate)
        {
            var kept = offer is { } end && now - end.Ended <= OfferFor ? end : null;
            var began = offHookAt is { } at && now - at <= DashLimits.CallLength ? at : (DateTimeOffset?)null;
            return string.Join('\t', RecordVersion, WordOf(last), MomentOf(began), MomentOf(kept?.Ended), MomentOf(kept?.Began));
        }
    }

    /// <summary>The state a record kept, less what has run out by <paramref name="now"/>; a record that won't read is nothing.</summary>
    public static AfterCall From(string? record, DateTimeOffset now)
    {
        var watch = new AfterCall();
        var parts = (record ?? string.Empty).Split('\t');
        if (parts.Length != 5 || parts[0] != RecordVersion
            || !TryState(parts[1], out var state)
            || !TryMoment(parts[2], out var offHook) || !TryMoment(parts[3], out var ended) || !TryMoment(parts[4], out var began))
        {
            return watch;
        }

        if (offHook is { } at && now - at <= DashLimits.CallLength)
        {
            watch.offHookAt = at;
            watch.last = state;
        }
        else
        {
            // A call under way past a day was never heard to end: the next idle is an end of a call not heard to begin.
            watch.last = state == CallState.OffHook ? null : state;
        }
        if (ended is { } end && now - end <= OfferFor)
        {
            watch.offer = new CallEnd(end, began);
        }
        return watch;
    }

    /// <summary>
    /// Post's answer for <paramref name="end"/>, held in memory for the next time People waiting is in front to open After
    /// the call: an answer that lands while the screen is away is not lost to a start Android refuses from the background.
    /// An answer for a call that is no longer the one on offer is not held.
    /// </summary>
    public void Answered(CallEnd end, DashCall call)
    {
        lock (gate)
        {
            if (offer == end)
            {
                answer = call;
            }
        }
    }

    /// <summary>The answer held for <paramref name="end"/>, if Post's came and it is still the call on offer.</summary>
    public DashCall? AnswerFor(CallEnd end)
    {
        lock (gate)
        {
            return offer == end ? answer : null;
        }
    }

    // The record's own version, so a later shape is read as nothing rather than misread.
    private const string RecordVersion = "v1";

    private static readonly string[] StateWords = ["idle", "ringing", "off-hook"];

    private static string WordOf(CallState? state) => state is { } known ? StateWords[(int)known] : "-";

    private static string MomentOf(DateTimeOffset? moment) =>
        moment is { } at ? at.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) : "-";

    private static bool TryState(string word, out CallState? state)
    {
        state = null;
        if (word == "-")
        {
            return true;
        }
        var index = Array.IndexOf(StateWords, word);
        if (index < 0)
        {
            return false;
        }
        state = (CallState)index;
        return true;
    }

    private static bool TryMoment(string word, out DateTimeOffset? moment)
    {
        moment = null;
        if (word == "-")
        {
            return true;
        }
        if (!long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds) || milliseconds > MaxMoment)
        {
            return false;
        }
        moment = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        return true;
    }

    // The latest instant a DateTimeOffset holds, in Unix milliseconds.
    private const long MaxMoment = 253_402_300_799_999;
}
