namespace Codex.Domain.Post;

/// <summary>A child and the calendar her events go on; no calendar means hers go on the family's.</summary>
public sealed record ChildCalendar(ChildProfile Child, string? CalendarId);

/// <summary>Thrown by a write aimed at a calendar that is not one of the household's own: the work calendar above all, which is never written to.</summary>
public sealed class CalendarRefusedException(string message) : InvalidOperationException(message);

/// <summary>
/// The calendars Post may write to, and nothing else: the girls' own and the family's, as the household names them. Every write
/// asks <see cref="RequireWritable"/> first, so a calendar that arrives by any other road (an Outlook feed subscribed into Google,
/// a parent's primary) is refused by its absence from this list, whatever else is true of it.
/// </summary>
public sealed record EventHousehold(IReadOnlyList<ChildCalendar> Children, string? FamilyCalendarId, TimeZoneInfo Zone)
{
    /// <summary>The parents' own calendars, read (never written) to see whether anyone can take a girl somewhere. Never in <see cref="WritableIds"/>.</summary>
    public IReadOnlyList<string> ParentCalendarIds { get; init; } = [];

    public IEnumerable<string> WritableIds =>
        Children.Select(child => child.CalendarId).Append(FamilyCalendarId).Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!);

    public void RequireWritable(string? calendarId)
    {
        if (string.IsNullOrWhiteSpace(calendarId) || !WritableIds.Contains(calendarId, StringComparer.OrdinalIgnoreCase))
        {
            throw new CalendarRefusedException("That calendar isn’t one of the household’s own, so Post won’t write to it.");
        }
    }

    public IReadOnlyList<ChildProfile> Profiles => Children.Select(child => child.Child).ToList();

    /// <summary>Each matched girl's own calendar, and the family's for anyone with none or nobody placed. Never the same calendar twice.</summary>
    public IReadOnlyList<string> TargetsFor(ChildMatch match)
    {
        var targets = new List<string>();
        var needsFamily = match.Shared;
        foreach (var name in match.Names)
        {
            var calendar = Children.FirstOrDefault(child => string.Equals(child.Child.Name, name, StringComparison.OrdinalIgnoreCase))?.CalendarId;
            if (string.IsNullOrWhiteSpace(calendar))
            {
                needsFamily = true;
            }
            else if (!targets.Contains(calendar, StringComparer.OrdinalIgnoreCase))
            {
                targets.Add(calendar);
            }
        }

        if (needsFamily && !string.IsNullOrWhiteSpace(FamilyCalendarId) && !targets.Contains(FamilyCalendarId, StringComparer.OrdinalIgnoreCase))
        {
            targets.Add(FamilyCalendarId);
        }

        return targets;
    }
}
