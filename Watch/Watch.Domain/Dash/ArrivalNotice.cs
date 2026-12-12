namespace Watch.Domain.Dash;

/// <summary>
/// Dash's own notice for a text that arrived (Phase 2, release 1: Dash owns an actionable notification, not Post's
/// mirrored one, which Post now keeps on the phone). The arrival names only the correspondence (<see cref="DashArrived"/>),
/// so the notice takes its name and line from People waiting as Post answers it; a correspondence it doesn't hold, or no
/// answer, is still said as a text that came, opening People waiting, and offers no reply, since a reply needs to name who
/// it goes to. A named one opens its conversation and offers Reply, or Reply to all for a group.
/// </summary>
public sealed record ArrivalNotice(string Key, string Title, string? Line, bool Group, bool Named)
{
    /// <summary>The reply action's words, or null when the notice can't name who a reply would go to.</summary>
    public string? ReplyLabel => Named ? (Group ? DashWords.ReplyToAll : DashWords.Reply) : null;

    public static ArrivalNotice For(DashArrived arrived, IReadOnlyList<DashPerson>? people)
    {
        var person = people?.FirstOrDefault(waiting => string.Equals(waiting.Key, arrived.Key, StringComparison.Ordinal));
        if (person is null)
        {
            return new ArrivalNotice(arrived.Key, DashWords.TextArrived, null, false, false);
        }
        var line = string.IsNullOrWhiteSpace(person.Line) ? null : person.Line;
        return new ArrivalNotice(arrived.Key, person.Name, line, person.Group, true);
    }
}
