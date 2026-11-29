using System.Net;
using Constitution.Domain.Calendar;

namespace Constitution.Infrastructure.Calendar;

/// <summary>
/// Names the cause behind an unreadable calendar's sentence. The sentences are a closed set this assembly writes
/// (<see cref="CalendarErrors"/> and the constants on <see cref="GoogleHouseholdCalendars"/>), so the table is built from those very
/// strings rather than retyped: reword one and its cause follows it. Anything else is <see cref="CalendarCause.Unknown"/>, and the
/// trail says "reason unknown" instead of guessing.
/// </summary>
public static class CalendarCauses
{
    private static readonly Dictionary<string, CalendarCause> Known = new(StringComparer.Ordinal)
    {
        [GoogleHouseholdCalendars.OwnNotSet] = CalendarCause.NotSet,
        [GoogleHouseholdCalendars.FamilyNotSet] = CalendarCause.NotSet,
        [GoogleHouseholdCalendars.ChildrenNotSet] = CalendarCause.NotSet,
        [GoogleHouseholdCalendars.TooManyEvents] = CalendarCause.TooManyEvents,
        [CalendarErrors.Reason(HttpStatusCode.Unauthorized)] = CalendarCause.SignInRejected,
        [CalendarErrors.Reason(HttpStatusCode.Forbidden)] = CalendarCause.AccessRefused,
        [CalendarErrors.Reason(HttpStatusCode.NotFound)] = CalendarCause.NotFound,
        [CalendarErrors.Reason(HttpStatusCode.Gone)] = CalendarCause.Gone,
        [CalendarErrors.Reason(HttpStatusCode.TooManyRequests)] = CalendarCause.RateLimited,
        [CalendarErrors.Reason(HttpStatusCode.InternalServerError)] = CalendarCause.Unreachable,
        ["A calendar couldn’t be reached."] = CalendarCause.Unreachable,
        ["A calendar didn’t answer in time."] = CalendarCause.TimedOut,
    };

    public static CalendarCause Of(string reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return Known.TryGetValue(reason.Trim(), out var cause) ? cause : CalendarCause.Unknown;
    }
}
