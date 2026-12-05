namespace Watch.Domain.Beat;

/// <summary>What has just happened that might hand a held session back.</summary>
public enum HandBackCue
{
    /// <summary>The session finished on the wrist this moment.</summary>
    Finished,

    /// <summary>Beat was opened.</summary>
    Opened,

    /// <summary>Constitution's phone came within reach.</summary>
    PhoneNear,
}

/// <summary>
/// When the wrist tries again to hand a held session to Constitution (P14 D3, A29). A finished session goes at once; opening
/// Beat tries again once at least <see cref="Least"/> has passed since the last try; the phone coming near tries again once
/// the backing-off <see cref="Wait"/> has passed, a minute doubling to <see cref="Most"/>, so a phone flickering in and out of
/// reach does not resend a session every few seconds. There is no timer: nothing tries while Beat is closed and the phone stays
/// away. A watch holds at most <see cref="MostHeld"/> sessions, and past it the oldest are let go (<see cref="LetGo"/>), a
/// month of daily sessions the phone never saw. Chosen, not measured; the counts live in memory and start again with the
/// process. Pure.
/// </summary>
public static class HandBackPace
{
    public static readonly TimeSpan Least = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan Most = TimeSpan.FromMinutes(30);

    public const int MostHeld = 30;

    /// <summary>How long after a try that failed <paramref name="failures"/> times in a row the phone's return tries again.</summary>
    public static TimeSpan Wait(int failures)
    {
        if (failures <= 0)
        {
            return TimeSpan.Zero;
        }
        var doublings = Math.Min(failures - 1, 16);
        var wait = TimeSpan.FromTicks(Least.Ticks << doublings);
        return wait < Most ? wait : Most;
    }

    public static bool Due(HandBackCue cue, int failures, DateTimeOffset? lastTry, DateTimeOffset now)
    {
        if (cue == HandBackCue.Finished || lastTry is not { } last)
        {
            return true;
        }
        var since = now - last;
        return cue switch
        {
            HandBackCue.Opened => since >= Least,
            HandBackCue.PhoneNear => since >= Wait(failures),
            _ => throw new ArgumentOutOfRangeException(nameof(cue), cue, "Not a cue the hand-back knows."),
        };
    }

    /// <summary>The held sessions to let go, given every id held, oldest first: all but the newest <see cref="MostHeld"/>.</summary>
    public static IReadOnlyList<string> LetGo(IReadOnlyList<string> heldOldestFirst)
    {
        ArgumentNullException.ThrowIfNull(heldOldestFirst);
        return heldOldestFirst.Count <= MostHeld ? [] : heldOldestFirst.Take(heldOldestFirst.Count - MostHeld).ToList();
    }
}
