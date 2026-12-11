using System.Text.RegularExpressions;

namespace Codex.Domain.Post;

/// <summary>An event already on a calendar: what the planner compares an incoming occasion against, wherever it came from.</summary>
public sealed record ExistingEvent(
    string Id, string CalendarId, string Title, DateOnly Day, DateTimeOffset Start, DateTimeOffset End, bool AllDay, string? Location, bool IsRecurringInstance);

public enum ConfirmReason
{
    /// <summary>The reading was not sure of the occasion itself, so nothing is written until the owner says it is right.</summary>
    Unsure,

    /// <summary>The occasion would change an event that is already there, and the reading was not sure enough to do it unasked.</summary>
    ChangesAnEvent,

    /// <summary>The occasion runs into something else (an event, both parents, a drive too long), so the owner decides which stands.</summary>
    Clash,
}

/// <summary>What to do with one incoming occasion on one calendar.</summary>
public abstract record EventDecision
{
    private EventDecision()
    {
    }

    public sealed record Create(ExtractedEvent Event, EventSlot Slot) : EventDecision;

    /// <param name="Changed">Which of "start", "end", "location" and "title" differ, for the record and the morning page.</param>
    public sealed record Update(ExistingEvent Existing, EventSlot Slot, IReadOnlyList<string> Changed, string? Location, string? Title) : EventDecision;

    public sealed record NoChange(ExistingEvent Existing) : EventDecision;

    /// <summary>Written only when the owner agrees, from the dog-ear.</summary>
    public sealed record Confirm(ExtractedEvent Event, EventSlot Slot, ExistingEvent? Existing, ConfirmReason Reason) : EventDecision;
}

/// <summary>
/// The three things an incoming occasion can be: new and free, a copy of something already there, or what a hold was waiting for.
/// The latest information is taken to be the most correct, so an existing event is never asked where it came from. What is touched is
/// kept small: a title is rewritten only on a hold, an end is never shortened by a message that states none, a location is changed only
/// when the message gives one, and a series is neither made twice nor rewritten.
/// </summary>
public static class EventPlanner
{
    private static readonly HashSet<string> HoldWords = new(StringComparer.Ordinal) { "hold", "tbd", "placeholder", "tentative" };

    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "of", "at", "for", "to", "in", "on", "with", "school", "day",
    };

    public static EventDecision Decide(ExtractedEvent incoming, EventSlot slot, IReadOnlyList<ExistingEvent> onThatDay)
    {
        var existing = onThatDay.Where(item => item.Day == incoming.StartsOn).FirstOrDefault(item => Matches(item, incoming, slot));
        if (existing is null)
        {
            return incoming.Confidence == EventConfidence.Low
                ? new EventDecision.Confirm(incoming, slot, null, ConfirmReason.Unsure)
                : new EventDecision.Create(incoming, slot);
        }

        if (incoming.Repeat is not null)
        {
            return new EventDecision.NoChange(existing);
        }

        var changed = new List<string>();
        var resulting = slot;
        if (existing.AllDay != slot.AllDay || existing.Start.UtcDateTime != slot.Start.UtcDateTime)
        {
            changed.Add("start");
        }

        if (incoming.EndsAt is null && !slot.AllDay && !existing.AllDay)
        {
            // Nothing was said about the end: the event keeps its length, wherever its start now is.
            var end = slot.Start + (existing.End - existing.Start);
            resulting = slot with { End = end };
        }

        if (existing.AllDay != resulting.AllDay || existing.End.UtcDateTime != resulting.End.UtcDateTime)
        {
            changed.Add("end");
        }

        string? location = null;
        if (!string.IsNullOrWhiteSpace(incoming.Location) && !string.Equals(incoming.Location, existing.Location, StringComparison.OrdinalIgnoreCase))
        {
            changed.Add("location");
            location = incoming.Location;
        }

        string? title = null;
        if (IsHold(existing.Title))
        {
            changed.Add("title");
            title = incoming.Title;
        }

        if (changed.Count == 0)
        {
            return new EventDecision.NoChange(existing);
        }

        return incoming.Confidence == EventConfidence.High
            ? new EventDecision.Update(existing, resulting, changed, location, title)
            : new EventDecision.Confirm(incoming, resulting, existing, ConfirmReason.ChangesAnEvent);
    }

    public static bool IsHold(string title) => Words(title).Any(HoldWords.Contains);

    private static bool Matches(ExistingEvent existing, ExtractedEvent incoming, EventSlot slot)
    {
        if (IsHold(existing.Title))
        {
            return existing.AllDay || slot.AllDay || (existing.Start < slot.End && slot.Start < existing.End);
        }

        var theirs = Significant(existing.Title);
        var ours = Significant(incoming.Title);
        if (theirs.Count == 0 || ours.Count == 0)
        {
            return false;
        }

        var shared = theirs.Intersect(ours).Count();
        return shared == Math.Min(theirs.Count, ours.Count) || shared * 2 >= theirs.Union(ours).Count();
    }

    private static HashSet<string> Significant(string title) => Words(title).Where(word => !Filler.Contains(word)).ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> Words(string title) =>
        Regex.Matches(title.ToLowerInvariant(), @"[\p{L}\p{N}]+").Select(match => match.Value);
}
