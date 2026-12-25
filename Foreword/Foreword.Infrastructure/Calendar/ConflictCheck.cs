using Foreword.Domain.Calendar;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;

namespace Foreword.Infrastructure.Calendar;

/// <summary>One check's result, and the line the log keeps: counts only, never a title.</summary>
public sealed record ConflictRun(IReadOnlyList<Conflict> Found, int DaysRead, int DaysUnread)
{
    public string LogLine() =>
        $"CONFLICTS {Found.Count} found (overlap {Count(ConflictKind.Overlap)}, pickup {Count(ConflictKind.Pickup)}, drive {Count(ConflictKind.Drive)}); " +
        $"{DaysRead} days read, {DaysUnread} unread";

    private int Count(ConflictKind kind) => Found.Count(conflict => conflict.Kind == kind);
}

/// <summary>
/// The conflict dog-ear's week (Release 2, the owner's approved mock-up): each of the next seven days read as the
/// morning reads it, the drives the adults' days need measured once a run, and <see cref="Conflicts.Find"/> asked
/// of each. A day that won't read is counted and passed over; the rest still say what they hold.
/// </summary>
public sealed class ConflictCheck(
    Func<DateOnly, Task<IReadOnlyList<CalendarEvent>>> dayEvents,
    IRouteClient routes,
    PersonColumn owner,
    IReadOnlyList<PersonColumn> adults,
    IReadOnlyList<PersonColumn> children,
    int days = 7)
{
    private const string Home = TravelTable.DefaultHome;

    public async Task<ConflictRun> RunAsync(DateOnly today)
    {
        var found = new List<Conflict>();
        var measured = new Dictionary<(string, string), int>();
        var asked = new HashSet<(string, string)>();
        var read = 0;
        var unread = 0;

        for (var offset = 0; offset < days; offset++)
        {
            var date = today.AddDays(offset);
            IReadOnlyList<CalendarEvent> events;
            try
            {
                events = await dayEvents(date);
                read++;
            }
            catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or IOException)
            {
                unread++;
                continue;
            }

            // The legs this day needs that this run hasn't asked about yet, asked in one call.
            var legs = adults
                .SelectMany(adult => TravelPlan.For([.. events.Where(e => e.Columns.Contains(adult) && e.Kind == EventKind.Normal)], Home, (_, _) => 1))
                .Select(travel => (travel.From, To: travel.Event.Location!.Trim()))
                .Where(leg => asked.Add(leg))
                .ToList();

            if (legs.Count > 0)
            {
                var answer = await routes.Measure(legs, date.ToDateTime(new TimeOnly(7, 0)));
                foreach (var (from, to, minutes) in answer.Legs)
                {
                    measured[(from, to)] = minutes;
                }
            }

            var table = TravelTable.Of(Home, measured.Select(leg => (leg.Key.Item1, leg.Key.Item2, leg.Value)));
            found.AddRange(Conflicts.Find(date, events, owner, adults, children, Home, table.Minutes));
        }

        return new ConflictRun(found, read, unread);
    }
}
