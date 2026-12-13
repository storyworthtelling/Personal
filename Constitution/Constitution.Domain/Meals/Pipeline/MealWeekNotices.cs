using Constitution.Domain.Notices;

namespace Constitution.Domain.Meals.Pipeline;

/// <summary>
/// The cause keys the meal run files <see cref="NoticeKind.WeekNotPlanned"/> under, and the Waiting page's words for each (Phase 2, release 1). The workout
/// run keeps its own key (<c>week:not-planned</c>), so a meal week planned never takes the workout notice away, nor the other way round. Each key names the
/// reason only; the words name no calendar, person or card.
/// </summary>
public static class MealNotPlannedCause
{
    /// <summary>Every meal cause key starts with this. Frozen with the words after it: the board is in memory, but a key is how a notice is found again.</summary>
    public const string Prefix = "week:meals-not-planned:";

    public const string Title = "Dinners couldn’t be planned";

    private const string Generic = "Constitution couldn’t plan the dinners, so none were written to a calendar or sent to the tablet. It looks again at the next run.";

    public static string KeyFor(MealNotPlannedBecause because) => Prefix + Word(because);

    public static bool IsMeal(string causeKey) => causeKey?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    /// <summary>Whether the owner mends this one in Settings (the setup), which is where the row's button goes.</summary>
    public static bool MendedInSettings(string causeKey) =>
        causeKey == KeyFor(MealNotPlannedBecause.NotConfigured) || causeKey == KeyFor(MealNotPlannedBecause.NoOneToPlan);

    /// <summary>The Waiting page's body for a meal cause key; an unknown word gets the plain general sentence.</summary>
    public static string Explain(string causeKey)
    {
        foreach (var because in Enum.GetValues<MealNotPlannedBecause>())
        {
            if (causeKey == KeyFor(because) && Sentence(because) is { } sentence)
            {
                return sentence;
            }
        }

        return Generic;
    }

    private static string? Sentence(MealNotPlannedBecause because) => because switch
    {
        MealNotPlannedBecause.NotConfigured =>
            "There’s no household setup on this phone yet, so there are no rules to plan dinners by. Finish the setup in Settings.",
        MealNotPlannedBecause.NoOneToPlan =>
            "The household setup names nobody to cook, so there’s nobody to plan dinners for. Name the cooks in Settings.",
        MealNotPlannedBecause.RecipesUnavailable =>
            "The recipe box couldn’t be read, so no dinners were planned. Constitution looks again at the next run.",
        MealNotPlannedBecause.HistoryUnreadable =>
            "The record of past dinners couldn’t be read, so no dinners were planned rather than repeat last week’s.",
        MealNotPlannedBecause.TasteUnreadable =>
            "What the household likes couldn’t be read, so no dinners were planned rather than risk one somebody turned down.",
        MealNotPlannedBecause.CalendarsUnreadable =>
            "A calendar couldn’t be read, so nobody’s evenings are known and no dinners were planned. Constitution looks again at the next run.",
        _ => null,
    };

    private static string Word(MealNotPlannedBecause because) => because switch
    {
        MealNotPlannedBecause.NotThePlanner => "not-the-planner",
        MealNotPlannedBecause.PlanningNotReady => "planning-not-ready",
        MealNotPlannedBecause.NoOneToPlan => "no-one-to-plan",
        MealNotPlannedBecause.NotConfigured => "not-configured",
        MealNotPlannedBecause.RecipesUnavailable => "recipes-unavailable",
        MealNotPlannedBecause.BoxTooSmall => "box-too-small",
        MealNotPlannedBecause.HistoryUnreadable => "history-unreadable",
        MealNotPlannedBecause.TasteUnreadable => "taste-unreadable",
        MealNotPlannedBecause.CalendarsUnreadable => "calendars-unreadable",
        _ => throw new ArgumentOutOfRangeException(nameof(because), because, "This reason has no cause word; add one here."),
    };
}

/// <summary>
/// What a meal run says behind the dog-ear (Phase 2, release 1). The run used to say nothing when it could not plan, so the week plan simply never
/// appeared. Now: a box short of ten cards is <see cref="NoticeKind.BoxUnderTen"/> (its Scan a card button is the way on); any other reason the
/// household can mend is <see cref="NoticeKind.WeekNotPlanned"/> under that reason's own key, one at a time; a run that plans takes both away. Not being
/// the planner, or not yet being able to say so, is no trouble and clears them too, since the other phone's week is what this one waits for.
/// </summary>
public static class MealWeekNotices
{
    /// <summary>The cause the box notice is filed under. Frozen.</summary>
    public const string BoxUnderTenCause = "box:under-ten";

    /// <summary>States what a run found. Returns whether the board changed.</summary>
    public static bool Apply(NoticeBoard board, MealWeekOutcome outcome, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(board);
        ArgumentNullException.ThrowIfNull(outcome);

        MealNotPlannedBecause? because = outcome switch
        {
            MealWeekOutcome.NotPlanned notPlanned => notPlanned.Because,
            MealWeekOutcome.Planned { Report.Week.Stop: MealStop.BoxTooSmall } => MealNotPlannedBecause.BoxTooSmall,
            MealWeekOutcome.Planned { Report.Week.Stop: MealStop.CalendarUnreadable } => MealNotPlannedBecause.CalendarsUnreadable,
            MealWeekOutcome.Planned => null,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "This kind of outcome has no notice; add one here."),
        };

        switch (because)
        {
            case null or MealNotPlannedBecause.NotThePlanner or MealNotPlannedBecause.PlanningNotReady:
                return ResolveMealCauses(board, keep: null) | board.Resolve(BoxUnderTenCause);
            case MealNotPlannedBecause.BoxTooSmall:
                return ResolveMealCauses(board, keep: null) | board.Raise(NoticeKind.BoxUnderTen, BoxUnderTenCause, now);
            default:
                var key = MealNotPlannedCause.KeyFor(because.Value);
                return ResolveMealCauses(board, key) | board.Resolve(BoxUnderTenCause) | board.Raise(NoticeKind.WeekNotPlanned, key, now);
        }
    }

    private static bool ResolveMealCauses(NoticeBoard board, string? keep)
    {
        var changed = false;
        foreach (var notice in board.Waiting().ToList())
        {
            if (notice.Kind == NoticeKind.WeekNotPlanned && MealNotPlannedCause.IsMeal(notice.CauseKey) && notice.CauseKey != keep)
            {
                changed |= board.Resolve(notice.CauseKey);
            }
        }

        return changed;
    }
}
