namespace Foreword.Domain.Tasks;

/// <summary>
/// What a task <b>does</b>, not where it came from (T3). One list, three behaviours: a rule repeats
/// on a simple schedule, a smart task places itself, a once task happens and is gone.
/// </summary>
public enum TaskKind
{
    /// <summary>Repeats on a schedule. "Vitamins, every day." "Bins out, the night before collection."</summary>
    Rule,

    /// <summary>Places itself in a window, by conditions. "Mow the lawn, once this weekend, if it's dry."</summary>
    Smart,

    /// <summary>Happens once and is gone. These live in Google Tasks; Foreword mirrors them.</summary>
    Once,
}

/// <summary>
/// The unit a rule repeats by. A rule repeats every <see cref="ForewordTask.Every"/> of these. Stored as a word,
/// so the two added later read on any phone that has them.
/// </summary>
public enum Repeat
{
    Daily,
    Weekly,
    Monthly,
    Yearly,
}

/// <summary>Which day of the month a monthly or yearly rule falls on, worked out from the day it started.</summary>
public enum MonthlyBy
{
    /// <summary>The same date ("the 26th"), the month's last day when the month is shorter.</summary>
    Date,

    /// <summary>The same weekday counted from the start, or from the end when it started in the last week ("the last Friday").</summary>
    Weekday,

    /// <summary>The month's last day.</summary>
    LastDay,
}

/// <summary>The stretch of a week a smart task may place itself in.</summary>
public enum TaskWindow
{
    AnyDay,
    Weekend,
    Weekdays,
}

/// <summary>What a smart task does when no day in its window qualifies.</summary>
public enum NoDayFallback
{
    /// <summary>Print on the preferred day regardless — the rule is a preference, not a condition.</summary>
    PrintAnyway,

    /// <summary>Let the week pass. Some things genuinely cannot be done in the rain.</summary>
    SkipTheWeek,
}

/// <summary>
/// The months a task applies to, inclusive at both ends and allowed to wrap the new year — "November
/// to February" is a real season and a range that only counted upwards would make it empty.
/// </summary>
public readonly record struct SeasonRange(int FromMonth, int ToMonth)
{
    public static SeasonRange AllYear { get; } = new(1, 12);

    public bool IsAllYear => FromMonth == 1 && ToMonth == 12;

    public bool Includes(DateOnly date) =>
        FromMonth <= ToMonth
            ? date.Month >= FromMonth && date.Month <= ToMonth
            : date.Month >= FromMonth || date.Month <= ToMonth;
}

/// <summary>
/// One thing the owner wants to do, in the shape Foreword keeps it.
///
/// <para>A <see cref="TaskKind.Once"/> task is a <b>mirror</b> of a Google task rather than a copy:
/// its title and due date are written back rather than kept here, so the two can never disagree.
/// The rest live only in Foreword, because Google Tasks cannot express any of them.</para>
/// </summary>
public sealed record ForewordTask
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required TaskKind Kind { get; init; }

    /// <summary>
    /// Where in the day the owner put it, or nothing when they have not said. A choice, never an
    /// inference from the title, so a task with no keyword in it still lands where it belongs
    /// instead of in the middle column. A repeating task keeps it every day it comes round.
    /// </summary>
    public TaskBand? When { get; init; }

    /// <summary>
    /// How many minutes it takes, when someone has said — the owner, or Claude's suggestion that
    /// they accepted. Read through <see cref="TaskMinutes.For"/>, which guesses when this is empty.
    /// </summary>
    public int? Minutes { get; init; }

    // ---- a rule ----
    public Repeat Repeat { get; init; } = Repeat.Daily;

    /// <summary>The day a weekly rule fires, from before a week could hold several. Read through <see cref="Recurrence.WeekDays"/>.</summary>
    public DayOfWeek? On { get; init; }

    /// <summary>How many units apart: every 2 weeks, every 3 months. One unless the owner said otherwise.</summary>
    public int Every { get; init; } = 1;

    /// <summary>The days a weekly rule fires. Tuesday and Thursday are one task, not two.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; init; } = [];

    /// <summary>
    /// The day the rule started: what "every other", a month's date or weekday, and "after it's done" before its
    /// first tick count from.
    /// </summary>
    public DateOnly? Starts { get; init; }

    public MonthlyBy MonthlyBy { get; init; } = MonthlyBy.Date;

    /// <summary>
    /// Counts from when it was last done (<see cref="DoneOn"/>, the page's tick) rather than from the calendar, and
    /// prints every morning once due until it is ticked. A filter, a haircut.
    /// </summary>
    public bool FromDone { get; init; }

    // ---- a smart task ----
    public TaskWindow Window { get; init; } = TaskWindow.AnyDay;

    /// <summary>The day it would rather be, when more than one qualifies.</summary>
    public DayOfWeek? Prefers { get; init; }

    /// <summary>Consecutive hours without rain it needs. Null when the weather is irrelevant to it.</summary>
    public int? DryHoursNeeded { get; init; }

    public SeasonRange Season { get; init; } = SeasonRange.AllYear;

    public NoDayFallback IfNoDay { get; init; } = NoDayFallback.PrintAnyway;

    // ---- a once task ----
    public string? GoogleTaskId { get; init; }

    /// <summary>
    /// The list it lives in. Half the address — the API addresses a task as
    /// <c>lists/{tasklist}/tasks/{task}</c>, so an edit written back without it goes nowhere.
    /// </summary>
    public string? GoogleListId { get; init; }
    public DateOnly? Due { get; init; }

    /// <summary>
    /// Closed in Google's own app. It still appears in the list, struck through, so the owner can see
    /// <i>why</i> it will not print — a task that simply vanished would read as one Foreword lost.
    /// </summary>
    public bool CompletedInGoogle { get; init; }

    /// <summary>
    /// The day the owner ticked it off on the page, read back the next morning. A once task that is done never prints
    /// again; a repeating one is never closed, since it comes round on its own day.
    /// </summary>
    public DateOnly? DoneOn { get; init; }

    /// <summary>Mornings a once task printed and was not checked off (<see cref="PutOffs"/>).</summary>
    public int PutOff { get; init; }

    /// <summary>When its put-off block stands on the owner's calendar, followed if the owner moves it.</summary>
    public DateTime? BlockAt { get; init; }

    /// <summary>
    /// The owner's sentence was kept but never parsed — the network was down when they typed it. It
    /// prints as a plain once task and is re-read on the next run that reaches Claude, so a rule
    /// typed on a dead network becomes a rule without anyone retyping it.
    /// </summary>
    public bool Unparsed { get; init; }

    /// <summary>What they actually typed, kept so an unparsed task can be read again later.</summary>
    public string Written { get; init; } = string.Empty;
}

/// <summary>
/// The away pause (A1): two dates and three toggles.
///
/// <para>The one thing the owner asked for that Google Tasks cannot express. A recurring task that
/// fires while you are away is worse than useless — it prints on a page you are not reading and
/// comes back as a backlog you did not fail to do. So a paused task is <b>not late and does not pile
/// up</b>: the mornings simply pass, and the one after is ordinary.</para>
///
/// <para>What is <i>not</i> paused matters as much. The morning still goes out by default, because a
/// holiday is exactly when a day sheet earns its place; and anything with a date of its own — a
/// flight, a ranger talk — keeps printing, because it did not come from a rule.</para>
/// </summary>
public sealed record AwayPause
{
    public DateOnly? From { get; init; }
    public DateOnly? Until { get; init; }

    public bool PauseRecurring { get; init; } = true;
    public bool PauseWorkBlocks { get; init; } = true;

    /// <summary>Whether a document goes out at all. Yes by default — see above.</summary>
    public bool StillDeliver { get; init; } = true;

    public static AwayPause None { get; } = new();

    /// <summary>Inclusive at both ends: the last morning away is still a morning away.</summary>
    public bool Covers(DateOnly date) =>
        From is { } from && Until is { } until && date >= from && date <= until;

    /// <summary>How many mornings the trip covers, for the line the screen prints.</summary>
    public int Mornings =>
        From is { } from && Until is { } until && until >= from
            ? until.DayNumber - from.DayNumber + 1
            : 0;
}
