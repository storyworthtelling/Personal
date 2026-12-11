namespace Codex.Domain.Post;

public enum ClashKind
{
    /// <summary>Something else is on that calendar at that time.</summary>
    Overlap,

    /// <summary>Every parent whose calendar is known is busy then, so nobody can take her.</summary>
    NobodyCanTake,

    /// <summary>The drive from the event before, or to the event after, is longer than the time between them.</summary>
    TooFarApart,
}

/// <summary>What an incoming occasion runs into: the kind, the other event's title and times, and its place if it has one.</summary>
public sealed record EventClash(ClashKind Kind, string Title, DateTimeOffset Start, DateTimeOffset End, string? Place);

/// <summary>
/// The rules for when an occasion that would be written clashes with the day. Pure: the calendars and the drive times are read
/// by the caller, and an unknown drive time or an unread parent calendar is never a conflict (nobody could look is not "busy").
/// All-day events on either side are ignored, and an all-day occasion is not checked.
/// </summary>
public static class ConflictCheck
{
    public static EventClash? Find(
        EventSlot slot, string? location, IReadOnlyList<ExistingEvent> onCalendar,
        IReadOnlyList<IReadOnlyList<ExistingEvent>> parentDays, IReadOnlyDictionary<(string From, string To), int> driveMinutes)
    {
        if (slot.AllDay)
        {
            return null;
        }

        var timed = onCalendar.Where(item => !item.AllDay).ToList();
        if (timed.FirstOrDefault(item => Overlaps(slot, item)) is { } over)
        {
            return From(ClashKind.Overlap, over);
        }

        if (parentDays.Count > 0)
        {
            var blockers = parentDays.Select(day => day.FirstOrDefault(item => !item.AllDay && Overlaps(slot, item))).ToList();
            if (blockers.All(item => item is not null))
            {
                return From(ClashKind.NobodyCanTake, blockers[0]!);
            }
        }

        if (!string.IsNullOrWhiteSpace(location))
        {
            var (before, after) = Neighbours(slot, timed);
            if (before is { Location: { } from } && Needs(driveMinutes, from, location, slot.Start - before.End) )
            {
                return From(ClashKind.TooFarApart, before);
            }

            if (after is { Location: { } to } && Needs(driveMinutes, location, to, after.Start - slot.End))
            {
                return From(ClashKind.TooFarApart, after);
            }
        }

        return null;
    }

    /// <summary>The place pairs whose drive time is worth asking for: from the event just before to here, and from here to the event just after.</summary>
    public static IReadOnlyList<(string From, string To)> DrivesNeeded(EventSlot slot, string? location, IReadOnlyList<ExistingEvent> onCalendar)
    {
        var pairs = new List<(string, string)>();
        if (slot.AllDay || string.IsNullOrWhiteSpace(location))
        {
            return pairs;
        }

        var (before, after) = Neighbours(slot, onCalendar.Where(item => !item.AllDay).ToList());
        if (before is { Location: { } from } && !Same(from, location))
        {
            pairs.Add((from, location));
        }

        if (after is { Location: { } to } && !Same(location, to))
        {
            pairs.Add((location, to));
        }

        return pairs;
    }

    private static bool Needs(IReadOnlyDictionary<(string From, string To), int> drives, string from, string to, TimeSpan gap) =>
        !Same(from, to) && drives.TryGetValue((from, to), out var minutes) && TimeSpan.FromMinutes(minutes) > gap;

    private static (ExistingEvent? Before, ExistingEvent? After) Neighbours(EventSlot slot, IReadOnlyList<ExistingEvent> timed) =>
        (timed.Where(item => item.End <= slot.Start && !string.IsNullOrWhiteSpace(item.Location)).OrderByDescending(item => item.End).FirstOrDefault(),
         timed.Where(item => item.Start >= slot.End && !string.IsNullOrWhiteSpace(item.Location)).OrderBy(item => item.Start).FirstOrDefault());

    private static bool Overlaps(EventSlot slot, ExistingEvent item) => item.Start < slot.End && slot.Start < item.End;

    private static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    private static EventClash From(ClashKind kind, ExistingEvent item) => new(kind, item.Title, item.Start, item.End, item.Location);
}
