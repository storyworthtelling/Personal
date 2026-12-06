using Constitution.Domain.Workouts;
using Storyworthtelling.Time;
using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>One planned day as the ink settled it: the day, the kind of session and how the page says it ended.</summary>
public sealed record InkDay(DateOnly Day, SessionKind Kind, SessionOutcome Outcome);

/// <summary>
/// The watch set beside the ink for one week: the calm lines the digest prints where the two disagree, and how many of the
/// person's sessions the watch asked them to ease off in (effort outside the plan, which the next week's plan is told).
/// </summary>
public sealed record WatchBesideInk(IReadOnlyList<string> Lines, int EaseOffSessions)
{
    public static readonly WatchBesideInk Nothing = new([], 0);
}

/// <summary>
/// W-8.1.2 (A25, A24): the watch is secondary evidence beside the ink. The ink stays the record; where the watch disagrees with
/// it the Saturday digest says so in one calm sentence, and a session the watch said Ease off in feeds the next week's plan.
/// Pure. A kept session is the person's when its workout id was made for them on that day (<see cref="BeatTodayPlan.KindOfWorkout"/>),
/// so a phone holding someone else's session never prints it. Words and counts only: no reading, minute or zone reaches a line.
/// An unread day (the page is silent) is no disagreement, and a week the watch recorded nothing in says nothing about ticks.
/// </summary>
public static class WatchAgainstInk
{
    /// <summary>Sessions with an Ease off in a week at which the next week is eased, as two skips are.</summary>
    public const int EaseOffSessionsThatEase = 2;

    public static WatchBesideInk Compare(string person, DateOnly weekStart, IReadOnlyList<InkDay> ink, IReadOnlyList<KeptSession> kept)
    {
        ArgumentNullException.ThrowIfNull(person);
        ArgumentNullException.ThrowIfNull(ink);
        ArgumentNullException.ThrowIfNull(kept);

        var theirs = Theirs(kept, person, weekStart, weekStart.AddDays(6));
        var lines = new List<string>();
        foreach (var day in ink.OrderBy(item => item.Day))
        {
            var onTheWrist = theirs.Where(item => item.Day == day.Day).ToList();
            var named = $"{day.Day.DayOfWeek}’s {Words(day.Kind)}";
            switch (day.Outcome)
            {
                case SessionOutcome.Done when onTheWrist.Count == 0 && theirs.Count > 0:
                    lines.Add($"{named} is checked off on the page; the watch has nothing for it.");
                    break;
                case SessionOutcome.Done when onTheWrist.All(item => item.Session.Ended == SessionEnd.Stopped) && onTheWrist.Count > 0:
                    lines.Add($"{named} is checked off on the page; the watch was stopped before the end.");
                    break;
                case SessionOutcome.Skipped when onTheWrist.Count > 0:
                    lines.Add($"{named} is crossed out on the page, but the watch has it.");
                    break;
            }

            var easeOffs = onTheWrist.Sum(item => item.Session.EaseOffs.Count);
            if (easeOffs > 0)
            {
                lines.Add($"{named}: the watch said Ease off {Quantities.Times(easeOffs)}.");
            }
        }

        return new WatchBesideInk(lines, theirs.Count(item => item.Session.EaseOffs.Count > 0));
    }

    /// <summary>
    /// How many of the person's sessions in the seven days before <paramref name="nextWeekStart"/> had an Ease off. Nothing kept,
    /// or a file that can't be read, is none: the watch is secondary evidence and never stops a week being planned.
    /// </summary>
    public static int EaseOffSessions(KeptSessionsRead read, string person, DateOnly nextWeekStart)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(person);
        return read is KeptSessionsRead.Held held
            ? Theirs(held.Sessions, person, nextWeekStart.AddDays(-7), nextWeekStart.AddDays(-1)).Count(item => item.Session.EaseOffs.Count > 0)
            : 0;
    }

    /// <summary>
    /// What the planner is told of a person's last week: the ink's done and skipped, and the sessions the watch said Ease off in.
    /// No store (no watch) is none. The kept file is read once per call.
    /// </summary>
    public static RecoveryInputs RecoveryOf(SkipLedger skips, IBeatSessionStore? wrist, string person, DateOnly weekStart)
    {
        ArgumentNullException.ThrowIfNull(skips);
        var kept = wrist?.Load() ?? new KeptSessionsRead.NothingYet();
        return skips.RecoveryFor(person, weekStart) with { WatchEaseOffSessionsLastWeek = EaseOffSessions(kept, person, weekStart) };
    }

    private static List<KeptSession> Theirs(IReadOnlyList<KeptSession> kept, string person, DateOnly first, DateOnly last) =>
        kept.Where(item => item.Day >= first && item.Day <= last && BeatTodayPlan.KindOfWorkout(item.Session.Workout, person, item.Day) is not null).ToList();

    private static string Words(SessionKind kind) => kind switch
    {
        SessionKind.Strength => "strength",
        SessionKind.OutdoorCardio => "outdoor cardio",
        SessionKind.Treadmill => "treadmill",
        SessionKind.Mobility => "mobility",
        SessionKind.GentleWalk => "gentle walk",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "This kind of session has no words on the digest. Give it some on purpose."),
    };
}
