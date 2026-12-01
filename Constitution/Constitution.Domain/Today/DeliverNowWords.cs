using Constitution.Domain.Calendar;
using Constitution.Domain.Workouts.Pipeline;
using Storyworthtelling.Time;

namespace Constitution.Domain.Today;

/// <summary>
/// Today's Deliver now button and the one line it leaves on the page. The press runs what the delivery schedule runs (the workout week and
/// the meal pass); this is only the wording.
/// </summary>
public static class DeliverNowWords
{
    /// <summary>The button's label.</summary>
    public const string Label = "Deliver now";

    /// <summary>The status line while the runs are in flight (loading is words, not a spinner).</summary>
    public const string Working = "Delivering the week…";

    /// <summary>The line once the workout run has finished: planned and sent, or not planned, with the Waiting page saying why.</summary>
    public static string Line(bool planned) => planned
        ? "The week is planned and sent to the tablet."
        : "The week wasn’t planned. The Waiting page says why.";

    /// <summary>
    /// The line for a planned week, with its calendar problems. A calendar that could not be read leaves that adult out of the plan, so for this
    /// phone's adult "no session today" would be a lie by omission: it says the calendar instead, with the reason. Another adult's problem is
    /// added to whatever the line already says.
    /// </summary>
    /// <summary>
    /// What a failure was, in the head's words: ": " then each distinct description, joined with "; ", or nothing when there is no describer or no failure
    /// to describe. The head passes the shared plain-error rule in, since this assembly cannot reach it.
    /// </summary>
    public static string Why(IEnumerable<Exception?> failures, Func<Exception, string>? describe)
    {
        ArgumentNullException.ThrowIfNull(failures);
        if (describe is null)
        {
            return string.Empty;
        }

        var reasons = failures.OfType<Exception>().Select(failure => describe(failure).Trim().TrimEnd('.')).Where(reason => reason.Length > 0).Distinct().ToList();
        return reasons.Count == 0 ? string.Empty : ": " + string.Join("; ", reasons);
    }

    public static (string Text, bool Problem) Line(WorkoutWeekReport report, Func<Exception, string>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(report);

        var baseLine = Line(report.Documents, report.DeliveredFor.Count, describe);
        if (report.CalendarProblems.Count == 0)
        {
            return baseLine;
        }

        var mine = report.CalendarProblems.Where(item => report.DeliveredFor.Any(name => string.Equals(name, item.Person, StringComparison.OrdinalIgnoreCase))).ToList();
        var theirs = report.CalendarProblems.Except(mine).ToList();
        var parts = new List<string>();
        if (mine.Count > 0 && !report.Documents.Any(document => document.Verdict is DocumentVerdict.Delivered or DocumentVerdict.Replaced))
        {
            parts.Add("The week is planned, but a calendar couldn’t be read, so no sessions were made for you.");
            parts.AddRange(Reasons(mine));
        }
        else
        {
            parts.Add(baseLine.Text);
            if (mine.Count > 0)
            {
                parts.Add("A calendar couldn’t be read for you.");
                parts.AddRange(Reasons(mine));
            }
        }

        if (theirs.Count > 0)
        {
            parts.Add("A calendar couldn’t be read for someone else in the household.");
            parts.AddRange(Reasons(theirs));
        }

        return (string.Join(" ", parts), true);
    }

    private static IEnumerable<string> Reasons(IEnumerable<PersonCalendarProblem> problems) =>
        problems.Select(item => item.Calendar.Reason.Trim()).Where(reason => reason.Length > 0).Distinct();

    /// <summary>
    /// The line for a week that was not planned: the run's own sentence for why, then each distinct calendar problem it found. All of it is fixed
    /// words that quote nothing the household wrote, so the Waiting notice's "couldn’t read a calendar or record" is no longer all the owner is told.
    /// </summary>
    public static (string Text, bool Problem) Line(WorkoutWeekOutcome.NotPlanned notPlanned)
    {
        ArgumentNullException.ThrowIfNull(notPlanned);

        var parts = new List<string> { "The week wasn’t planned.", notPlanned.Detail.Trim() };
        parts.AddRange(notPlanned.Unreadable.Select(calendar => calendar.Reason.Trim()).Distinct());
        return (string.Join(" ", parts.Where(part => part.Length > 0)), true);
    }

    /// <summary>
    /// The line for a week that was planned, said from what became of each page rather than from the plan alone: a planned week can send
    /// nothing (every page already there, the slot begun, the session off the calendar) or fail to (the tablet refused). A page that did not
    /// reach the tablet is a problem even when another did.
    /// </summary>
    public static (string Text, bool Problem) Line(IReadOnlyList<DocumentOutcome> documents, int deliversFor = 1, Func<Exception, string>? describe = null)
    {
        ArgumentNullException.ThrowIfNull(documents);

        if (deliversFor == 0)
        {
            return ("The week is planned, but this phone isn’t set to deliver for anyone. Choose who in Settings, under Household.", true);
        }

        var failures = documents.Where(document => document.Verdict is DocumentVerdict.NotDelivered or DocumentVerdict.NotBuilt).ToList();
        if (failures.Count > 0)
        {
            var count = Quantities.Count(failures.Count, "page");
            var why = Why(failures.Select(document => document.Failure), describe);
            return ($"The week is planned, but {count} didn’t reach the tablet{why}. It tries again at the next run.", true);
        }

        if (documents.Any(document => document.Verdict is DocumentVerdict.Delivered or DocumentVerdict.Replaced))
        {
            return (Line(planned: true), false);
        }

        if (documents.Any(document => document.Verdict == DocumentVerdict.Kept))
        {
            return ("The week is planned. A page already on the tablet was left as it is.", false);
        }

        var reasons = new[]
        {
            (DocumentVerdict.Unchanged, "already recorded as sent"),
            (DocumentVerdict.TooLate, "past their start"),
            (DocumentVerdict.NotOnCalendar, "not on the calendar"),
            (DocumentVerdict.Withdrawn, "taken off"),
        }
        .Select(reason => (Count: documents.Count(document => document.Verdict == reason.Item1), Words: reason.Item2))
        .Where(reason => reason.Count > 0)
        .Select(reason => $"{reason.Count} {reason.Words}")
        .ToList();

        return reasons.Count == 0
            ? ("The week is planned. No page was made because there is no session today.", false)
            : ($"The week is planned. No new pages went to the tablet: {string.Join(", ", reasons)}.", false);
    }
}
