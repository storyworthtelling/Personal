using System.Globalization;

namespace Storyworthtelling.Time;

/// <summary>
/// 12-hour, analog-sensibility time formats per DESIGN.md §11:
/// lowercase meridiem, no leading zero.
/// </summary>
public static class TimeFormats
{
    /// <summary>"7:30 pm" for an instant, in the viewer's zone.</summary>
    public static string Clock12(DateTimeOffset moment, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return Clock12(TimeZoneInfo.ConvertTime(moment, zone).DateTime);
    }

    public static string Clock12(DateTime moment) =>
        moment.ToString("h:mm", CultureInfo.InvariantCulture) +
        (moment.Hour < 12 ? " am" : " pm");

    /// <summary>
    /// The hour alone — "3pm", "10am", "12pm". For places with room for a time but not for a time
    /// and its minutes: a chart axis, or a sentence naming when the day peaks.
    ///
    /// <para>The format string is "%h", not "h": a single-character format string is read as a
    /// STANDARD specifier rather than a custom one, and "h" is not a standard specifier, so the
    /// plain version throws a FormatException at the moment it is asked for a time.</para>
    /// </summary>
    public static string Hour12(DateTime moment) =>
        moment.ToString("%h", CultureInfo.InvariantCulture) + (moment.Hour < 12 ? "am" : "pm");

    /// <summary>
    /// A wall-clock time carrying its minutes only when it has any — "8", "8:30", "12". For a
    /// span a person says out loud: "Weekdays 8 – 4".
    ///
    /// <para>Like <see cref="Hour12"/> this must use "%h" rather than "h", for the same reason:
    /// a single-character format string is read as a STANDARD specifier, "h" is not one, and the
    /// plain version throws a FormatException the moment it is asked for a time on the hour. It
    /// lives here so that rule is written once — a caller that re-derives it gets it wrong.</para>
    /// </summary>
    public static string ClockShort(TimeOnly time) =>
        time.Minute == 0
            ? time.ToString("%h", CultureInfo.InvariantCulture)
            : time.ToString("h:mm", CultureInfo.InvariantCulture);

    public static string DateLong(DateTime moment) =>
        moment.ToString("dddd, MMMM d", CultureInfo.InvariantCulture);

    /// <summary>"Nov 28", with the year only when it is not <paramref name="now"/>'s: "Nov 28, 2025".</summary>
    public static string DayShort(DateTime moment, DateTime now) =>
        moment.ToString(moment.Year == now.Year ? "MMM d" : "MMM d, yyyy", CultureInfo.InvariantCulture);

    public static string Stamp(DateTime moment) =>
        moment.ToString("MMM d", CultureInfo.InvariantCulture) + ", " + Clock12(moment);
}
