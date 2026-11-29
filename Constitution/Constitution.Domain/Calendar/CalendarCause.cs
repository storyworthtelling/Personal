namespace Constitution.Domain.Calendar;

/// <summary>Why a calendar could not be read, as a closed list: the trail prints these words and the log loop groups by them.</summary>
public enum CalendarCause
{
    /// <summary>No calendar was chosen for it in the household setup.</summary>
    NotSet,

    /// <summary>Google didn’t accept the sign-in (401).</summary>
    SignInRejected,

    /// <summary>Google refused access, usually because the calendar isn’t shared (403).</summary>
    AccessRefused,

    /// <summary>Google had no such calendar, usually because it isn’t shared (404).</summary>
    NotFound,

    /// <summary>The calendar or event is gone (410).</summary>
    Gone,

    /// <summary>Google asked Constitution to slow down.</summary>
    RateLimited,

    /// <summary>Google couldn’t answer, or the calendar couldn’t be reached.</summary>
    Unreachable,

    /// <summary>The client’s own timeout fired.</summary>
    TimedOut,

    /// <summary>More events than can be read at once.</summary>
    TooManyEvents,

    /// <summary>A reason this list has no name for; the trail says so rather than guess.</summary>
    Unknown,
}
