namespace Foreword.Domain.Chores;

/// <summary>One person's day as the planner sees it: their cap, the free gaps they have, and whether they are away from home.</summary>
public sealed record PersonDay(string PersonId, ChoreCaps Caps, IReadOnlyList<TimeBlock> Gaps, bool Away = false);

/// <summary>Chores one person does together, in one stretch of the calendar.</summary>
public sealed record PlannedBlock(string PersonId, DateTime Start, DateTime End, IReadOnlyList<SharedChore> Chores)
{
    public int Minutes => (int)(End - Start).TotalMinutes;
}

public enum NotPlanned
{
    /// <summary>More than the person gives that day, however empty it is.</summary>
    TooBigForTheDay,

    /// <summary>The day's cap or the count of chores is already used.</summary>
    OverTheCap,

    /// <summary>No free gap holds it.</summary>
    NoRoom,

    /// <summary>It needs somebody at home, and everybody is away.</summary>
    NobodyHome,
}

public sealed record Unplanned(SharedChore Chore, NotPlanned Why);

public sealed record ChoreDayPlan(
    DateOnly Date,
    IReadOnlyList<PlannedBlock> Blocks,
    IReadOnlyList<Unplanned> Unplanned,
    IReadOnlyDictionary<string, string> Assignments);

/// <summary>
/// Puts a day's chores into the gaps (owner's rulings). Each chore goes to the person it is for, or
/// else to whoever has the most of their day's minutes left, with no tally of who did what. A person
/// has at most <see cref="MaxChoresPerDay"/> chores and at most <see cref="MaxGaps"/> stretches, and chores fill
/// one stretch before another is opened. A day with no gap that fits adds nothing: what is left over
/// is not lost, it simply prints again tomorrow. Pure, and the same answer however often it is asked.
/// </summary>
public static class ChorePlanner
{
    public const int MaxChoresPerDay = 3;
    public const int MaxGaps = 2;

    public static ChoreDayPlan Plan(DateOnly date, IReadOnlyList<SharedChore> chores, IReadOnlyList<PersonDay> people)
    {
        var everyone = people.Select(person => new Working(person, date)).ToList();
        var assignments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var left = new List<Unplanned>();

        foreach (var chore in Ordered(chores, date))
        {
            var minutes = Foreword.Domain.Tasks.TaskMinutes.For(chore.Task);
            var candidates = CandidatesFor(chore, everyone, date);
            var reasons = new List<NotPlanned>();
            Working? chosen = null;

            foreach (var candidate in candidates)
            {
                var verdict = candidate.Check(minutes);
                if (verdict is null)
                {
                    if (chosen is null || candidate.CapLeft > chosen.CapLeft)
                    {
                        chosen = candidate;
                    }
                }
                else
                {
                    reasons.Add(verdict.Value);
                }
            }

            if (chosen is null)
            {
                left.Add(new Unplanned(chore, candidates.Count == 0 && everyone.Count > 0 ? NotPlanned.NobodyHome : Closest(reasons)));
                continue;
            }

            chosen.Place(chore, minutes);
            assignments[chore.Id] = chosen.Person.PersonId;
        }

        var blocks = everyone.SelectMany(w => w.Blocks).Select(b => b.ToPlanned()).ToList();
        return new ChoreDayPlan(date, blocks, left, assignments);
    }

    /// <summary>Open chores, oldest first. A chore with pieces is planned by its open pieces.</summary>
    private static IEnumerable<SharedChore> Ordered(IReadOnlyList<SharedChore> chores, DateOnly date)
    {
        var parents = chores
            .Where(chore => chore.ParentId is not null)
            .Select(chore => chore.ParentId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return chores
            .Where(chore => !chore.IsDoneOn(date) && !parents.Contains(chore.Id))
            .OrderBy(chore => chore.Task.Due ?? DateOnly.MaxValue)
            .ThenBy(chore => chore.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// Who may take it: the person it is for, else the one already standing in for them, else everybody. One that needs
    /// somebody at home never goes to a person who is away, so while its own person is away it is offered to the others.
    /// </summary>
    private static IReadOnlyList<Working> CandidatesFor(SharedChore chore, List<Working> everyone, DateOnly date)
    {
        var able = Foreword.Domain.Tasks.TaskAway.NeedsHome(chore.Task) ? everyone.Where(w => !w.Person.Away).ToList() : everyone;

        List<Working> Named(string? id) => [.. able.Where(w => string.Equals(w.Person.PersonId, id, StringComparison.OrdinalIgnoreCase))];

        return Named(chore.AssigneeId) is { Count: > 0 } theirs ? theirs
            : Named(chore.PersonOn(date)) is { Count: > 0 } standIn ? standIn
            : able;
    }

    /// <summary>What to say when nobody could take it: the reason nearest to fitting.</summary>
    private static NotPlanned Closest(List<NotPlanned> reasons) =>
        reasons.Contains(NotPlanned.NoRoom) ? NotPlanned.NoRoom
        : reasons.Contains(NotPlanned.OverTheCap) ? NotPlanned.OverTheCap
        : reasons.Count > 0 ? NotPlanned.TooBigForTheDay
        : NotPlanned.NoRoom;

    private sealed class Working(PersonDay person, DateOnly date)
    {
        private readonly int cap = person.Caps.MinutesFor(person.PersonId, date.DayOfWeek);
        private readonly List<Stretch> stretches = [];
        private int used;
        private int count;

        public PersonDay Person { get; } = person;

        public int CapLeft => cap - used;

        public IEnumerable<Stretch> Blocks => stretches;

        public NotPlanned? Check(int minutes)
        {
            if (minutes > cap)
            {
                return NotPlanned.TooBigForTheDay;
            }

            if (minutes > CapLeft || count >= MaxChoresPerDay)
            {
                return NotPlanned.OverTheCap;
            }

            return Room(minutes) is null ? NotPlanned.NoRoom : null;
        }

        public void Place(SharedChore chore, int minutes)
        {
            var room = Room(minutes)!.Value;
            if (room.Open is { } stretch)
            {
                stretch.Add(chore, minutes);
            }
            else
            {
                var fresh = new Stretch(Person.PersonId, room.Gap!.Value);
                fresh.Add(chore, minutes);
                stretches.Add(fresh);
            }

            used += minutes;
            count++;
        }

        /// <summary>An open stretch with room, else (while under the limit) the longest unused gap that fits.</summary>
        private (Stretch? Open, TimeBlock? Gap)? Room(int minutes)
        {
            var span = TimeSpan.FromMinutes(minutes);
            var open = stretches.FirstOrDefault(s => s.Gap.End - s.End >= span);
            if (open is not null)
            {
                return (open, null);
            }

            if (stretches.Count >= MaxGaps)
            {
                return null;
            }

            var free = Person.Gaps
                .Where(gap => gap.Length >= span && !stretches.Any(s => s.Gap == gap))
                .OrderByDescending(gap => gap.Length)
                .ThenBy(gap => gap.Start)
                .Cast<TimeBlock?>()
                .FirstOrDefault();
            return free is null ? null : (null, free);
        }
    }

    private sealed class Stretch(string personId, TimeBlock gap)
    {
        private readonly List<SharedChore> chores = [];

        public TimeBlock Gap { get; } = gap;

        public DateTime End { get; private set; } = gap.Start;

        public void Add(SharedChore chore, int minutes)
        {
            chores.Add(chore);
            End += TimeSpan.FromMinutes(minutes);
        }

        public PlannedBlock ToPlanned() => new(personId, Gap.Start, End, chores);
    }
}
