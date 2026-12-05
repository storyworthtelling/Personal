namespace Watch.Domain.Beat;

/// <summary>The watch's Do Not Disturb as Beat reads it: everything through, priority only, or anything else.</summary>
public enum QuietFilter
{
    All,
    Priority,
    Other,
}

/// <summary>What to do with the watch's Do Not Disturb.</summary>
public enum QuietMove
{
    /// <summary>Nothing.</summary>
    None,

    /// <summary>Turn it to priority for the set, and remember Beat did.</summary>
    Hold,

    /// <summary>A set began but Beat has no access to Do Not Disturb: texts are not held, and the log says so.</summary>
    NoAccess,

    /// <summary>Put it back to everything, and forget.</summary>
    Release,

    /// <summary>Forget that Beat held it, and leave it as the owner has it now.</summary>
    Forget,
}

/// <summary>
/// Texts held during a set, calls through (P14 D3, W-7.1.6, A26). Beat cannot reach into another app's buzz: Dash's text buzz
/// and the phone's bridged notifications are their own. The one way Wear OS lets an app hold them is the watch's own Do Not
/// Disturb, set to priority, so Beat does that, and only when the owner granted it that access and everything was coming
/// through, so it never overrides a quiet the owner chose. Whether a call rings under priority is the owner's own priority
/// setting (a setup step). When the set ends it puts everything back, and if the owner changed Do Not Disturb meanwhile it
/// leaves theirs alone. The same decision, made with no set running, lets go after a crash on the next open. Pure.
/// </summary>
public static class QuietSets
{
    public static QuietMove Decide(bool inSet, bool access, QuietFilter filter, bool held)
    {
        if (inSet)
        {
            return held || filter != QuietFilter.All ? QuietMove.None : access ? QuietMove.Hold : QuietMove.NoAccess;
        }
        if (!held)
        {
            return QuietMove.None;
        }
        return access && filter == QuietFilter.Priority ? QuietMove.Release : QuietMove.Forget;
    }
}
