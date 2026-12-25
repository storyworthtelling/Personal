using System.Globalization;

namespace Foreword.Domain.Document;

/// <summary>
/// What the pen did yesterday, said on this morning's page: what was added to the calendar and the tasks, what was
/// ticked off, and what did not land. Without it a page that was never read looks the same as one that was, which is
/// the silence this exists to end.
/// </summary>
public sealed record ReadBackReport
{
    public static ReadBackReport Nothing { get; } = new();

    public IReadOnlyList<string> EventsAdded { get; init; } = [];
    public IReadOnlyList<string> TasksAdded { get; init; } = [];
    public IReadOnlyList<string> Ticked { get; init; } = [];
    public IReadOnlyList<string> EventsNotAdded { get; init; } = [];
    public IReadOnlyList<string> TicksNotLanded { get; init; } = [];
    public IReadOnlyList<string> Blocked { get; init; } = [];

    /// <summary>The page was there and could not be read, so something written on it may be lost.</summary>
    public bool PageUnread { get; init; }

    public ReadBackReport WithEvent(string title) => this with { EventsAdded = [.. EventsAdded, title] };
    public ReadBackReport WithTask(string title) => this with { TasksAdded = [.. TasksAdded, title] };
    public ReadBackReport WithTick(string title) => this with { Ticked = [.. Ticked, title] };
    public ReadBackReport WithEventNotAdded(string title) => this with { EventsNotAdded = [.. EventsNotAdded, title] };
    public ReadBackReport WithTickNotLanded(string title) => this with { TicksNotLanded = [.. TicksNotLanded, title] };
    public ReadBackReport WithBlock(string title, DateTime at) =>
        this with { Blocked = [.. Blocked, $"{title} at {Storyworthtelling.Time.TimeFormats.Clock12(at)}"] };
    public ReadBackReport WithPageUnread() => this with { PageUnread = true };

    /// <summary>The lines the page prints, the failure first; none when the pen did nothing.</summary>
    public IReadOnlyList<string> Lines()
    {
        var lines = new List<string>();
        if (PageUnread)
        {
            lines.Add("Yesterday’s page couldn’t be read, so some of what you wrote may not have been added.");
        }

        Add(lines, "Added to the calendar: ", EventsAdded);
        Add(lines, "Added to your tasks: ", TasksAdded);
        Add(lines, "Checked off: ", Ticked);
        Add(lines, "Couldn’t add to the calendar — write it again: ", EventsNotAdded);
        Add(lines, "Couldn’t check off: ", TicksNotLanded);
        Add(lines, "Given a time on your calendar: ", Blocked);
        return lines;
    }

    /// <summary>One line for the weekly log loop: counts only, never what was written.</summary>
    public string LogLine(int carried) => string.Create(CultureInfo.InvariantCulture,
        $"READBACK {EventsAdded.Count} events, {TasksAdded.Count} tasks, {Ticked.Count} ticks, {EventsNotAdded.Count} not added, " +
        $"{TicksNotLanded.Count} not ticked, {Blocked.Count} given a time, {carried} carried, {(PageUnread ? "page unread" : "page read")}");

    private static void Add(List<string> lines, string lead, IReadOnlyList<string> titles)
    {
        if (titles.Count > 0)
        {
            lines.Add(lead + string.Join(", ", titles));
        }
    }
}
