using Foreword.Domain.Models;
using Storyworthtelling.Time;

namespace Foreword.Domain.Calendar;

/// <summary>The three kinds of trouble the conflict dog-ear looks for.</summary>
public enum ConflictKind
{
    /// <summary>Two of your own things at the same time.</summary>
    Overlap,

    /// <summary>A child's event ending somewhere with no adult free to collect them.</summary>
    Pickup,

    /// <summary>A drive that can't be made between one thing and the next.</summary>
    Drive,
}

/// <summary>
/// One conflict, in the words the Waiting page prints. <see cref="Key"/> is what "Not a problem" lets go of: a
/// pickup's carries no date, so a lesson that clashes every week is let go once.
/// </summary>
public sealed record Conflict(ConflictKind Kind, DateOnly Date, DateTime At, string Key, string Headline, string Detail);

/// <summary>
/// The conflict dog-ear's finder (Release 2, the owner's approved mock-up), one day at a time and pure: the day's
/// events with their columns assigned and work blocks added, the household's adults and children by column, and
/// the drives measured for the day.
/// </summary>
public static class Conflicts
{
    /// <summary>How long before a child's event ends an adult must already be free to collect them.</summary>
    private static readonly TimeSpan PickupLeeway = TimeSpan.FromMinutes(15);

    public static IReadOnlyList<Conflict> Find(
        DateOnly date,
        IReadOnlyList<CalendarEvent> events,
        PersonColumn owner,
        IReadOnlyList<PersonColumn> adults,
        IReadOnlyList<PersonColumn> children,
        string home,
        Func<string, string, int?> minutes)
    {
        var timed = events.Where(e => !e.IsAllDay && e.Kind != EventKind.OffDay).ToList();
        var found = new List<Conflict>();

        found.AddRange(Overlaps(date, timed, owner));
        found.AddRange(Pickups(date, timed, adults, children));

        foreach (var adult in adults)
        {
            var day = timed.Where(e => e.Columns.Contains(adult) && e.Kind == EventKind.Normal).ToList();
            foreach (var travel in TravelPlan.For(day, home, minutes).Where(travel => travel.Unreachable))
            {
                var before = day.Where(e => e.Start < travel.Event.Start).OrderByDescending(e => e.End).First();
                found.Add(new Conflict(
                    ConflictKind.Drive,
                    date,
                    travel.Event.Start,
                    $"drive|{date:yyyy-MM-dd}|{adult}|{travel.Event.Title}",
                    "Not enough time to get there",
                    $"{before.Title} ends at {TimeFormats.Clock12(before.End)} and it’s {Quantities.Count(travel.Minutes, "minute", "minutes")} to {travel.Event.Title}. " +
                    $"{adult} would be {Quantities.Count(travel.Late, "minute", "minutes")} late."));
            }
        }

        return [.. found.OrderBy(conflict => conflict.At).ThenBy(conflict => conflict.Kind)];
    }

    /// <summary>Your own things that overlap. Work blocks hold meetings rather than clash with them, and Foreword's own Task time moves itself.</summary>
    private static IEnumerable<Conflict> Overlaps(DateOnly date, IReadOnlyList<CalendarEvent> timed, PersonColumn owner)
    {
        var mine = timed
            .Where(e => e.Columns.Contains(owner) && e.Kind == EventKind.Normal && e.TaskTimeKey is null)
            .OrderBy(e => e.Start)
            .ToList();

        for (var i = 0; i < mine.Count; i++)
        {
            for (var j = i + 1; j < mine.Count && mine[j].Start < mine[i].End; j++)
            {
                var (first, second) = (mine[i], mine[j]);
                var detail = first.Start == second.Start
                    ? $"{first.Title} and {second.Title}, both at {TimeFormats.Clock12(first.Start)}."
                    : $"{first.Title} runs into {second.Title} at {TimeFormats.Clock12(second.Start)}.";

                yield return new Conflict(
                    ConflictKind.Overlap, date, second.Start,
                    $"overlap|{date:yyyy-MM-dd}|{first.Title}|{second.Title}",
                    "Two things at once", detail);
            }
        }
    }

    /// <summary>
    /// A child's event somewhere (it has a place) that no adult is going along to, ending while every adult is busy.
    /// </summary>
    private static IEnumerable<Conflict> Pickups(
        DateOnly date, IReadOnlyList<CalendarEvent> timed, IReadOnlyList<PersonColumn> adults, IReadOnlyList<PersonColumn> children)
    {
        if (adults.Count == 0)
        {
            yield break;
        }

        foreach (var child in children)
        {
            var away = timed.Where(e => e.Columns.Contains(child) && e.Kind == EventKind.Normal
                && !string.IsNullOrWhiteSpace(e.Location) && !e.Columns.Any(adults.Contains));

            foreach (var e in away)
            {
                var busy = adults.All(adult => timed.Any(other => other.Columns.Contains(adult)
                    && other.Start < e.End && other.End > e.End - PickupLeeway));
                if (!busy)
                {
                    continue;
                }

                var all = adults.Count switch { 1 => " is busy then.", 2 => " are both busy then.", _ => " are all busy then." };
                yield return new Conflict(
                    ConflictKind.Pickup, date, e.End,
                    $"pickup|{child}|{e.Title}",
                    $"Nobody picks {child} up",
                    $"{e.Title} ends at {TimeFormats.Clock12(e.End)}, and {Join(adults.Select(adult => adult.ToString()))}{all}");
            }
        }
    }

    private static string Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count <= 1 ? string.Concat(list) : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }
}

/// <summary>The words printed in a drive's band on The Day.</summary>
public static class TravelWords
{
    /// <summary>"25 min · leave 2:20", or for a drive that can't be made, "25 min · 5 min late".</summary>
    public static string Band(Travel travel) =>
        Quantities.Minutes(travel.Minutes) + " · " + (travel.Unreachable
            ? Quantities.Minutes(travel.Late) + " late"
            : "leave " + TimeFormats.ClockShort(TimeOnly.FromDateTime(travel.Leave)));
}
