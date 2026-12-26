using System.Text.Json;

namespace Codex.Domain.Post;

public enum ChangeKind
{
    Created,
    Updated,
}

/// <summary>An event's values at one moment: what an undo puts back.</summary>
public sealed record EventSnapshot(string Title, bool AllDay, DateTimeOffset Start, DateTimeOffset End, string? Location, string? Rule);

/// <summary>One thing Post did to a calendar. Kept on this phone only: nothing marks the event in the calendar itself.</summary>
public sealed record ChangeEntry(
    string Id, DateTimeOffset At, ChangeKind Kind, string CalendarId, string EventId, string SourceId, EventSnapshot? Before, EventSnapshot After, bool Undone);

/// <summary>An occasion waiting for the owner to say it is right (the dog-ear's job), with the event it would change if there is one.</summary>
public sealed record PendingEvent(string Id, string SourceId, DateTimeOffset At, string CalendarId, string? ExistingEventId, ConfirmReason Reason, ExtractedEvent Event, EventClash? Clash = null);

public abstract record UndoPlan
{
    private UndoPlan()
    {
    }

    public sealed record Delete(string CalendarId, string EventId) : UndoPlan;

    public sealed record Restore(string CalendarId, string EventId, EventSnapshot Before) : UndoPlan;
}

/// <summary>
/// What Post has done to the calendars, what it has already read, and what is waiting for a yes. With no marker on the events, this
/// is the only way to tell Post's events from anyone else's, so an undo is only as good as this book: if it is lost, what Post wrote
/// stays on the calendar and nothing says which events they were.
/// </summary>
public sealed record PostChangeBook(
    IReadOnlyList<ChangeEntry> Entries, IReadOnlyDictionary<string, DateTimeOffset> Seen, IReadOnlyList<PendingEvent> Pending)
{
    public const int MaxEntries = 500;
    public static readonly TimeSpan Keep = TimeSpan.FromDays(90);
    public static readonly TimeSpan KeepAsks = TimeSpan.FromDays(60);

    /// <summary>How long after its day an event's asks are kept: it may yet be moved.</summary>
    public static readonly TimeSpan KeepNotes = TimeSpan.FromDays(30);

    /// <summary>What the messages asked for beside each event (<see cref="PostAsks"/>).</summary>
    public IReadOnlyList<EventNote> Notes { get; init; } = [];

    public static PostChangeBook Empty { get; } = new([], new Dictionary<string, DateTimeOffset>(), []);

    public PostChangeBook Record(ChangeEntry entry) => this with { Entries = [.. Entries, entry] };

    public PostChangeBook MarkSeen(string sourceId, DateTimeOffset at) =>
        this with { Seen = new Dictionary<string, DateTimeOffset>(Seen) { [sourceId] = at } };

    public bool WasSeen(string sourceId) => Seen.ContainsKey(sourceId);

    public PostChangeBook AddPending(PendingEvent ask) => this with { Pending = [.. Pending.Where(item => item.Id != ask.Id), ask] };

    public PostChangeBook Resolve(string pendingId) => this with { Pending = Pending.Where(item => item.Id != pendingId).ToList() };

    /// <summary>A change taken back takes with it what its message asked for.</summary>
    public PostChangeBook MarkUndone(string changeId)
    {
        var undone = Entries.FirstOrDefault(entry => entry.Id == changeId);
        return this with
        {
            Entries = Entries.Select(entry => entry.Id == changeId ? entry with { Undone = true } : entry).ToList(),
            Notes = undone is null
                ? Notes
                : Notes.Where(note => note.CalendarId != undone.CalendarId || note.EventId != undone.EventId || note.SourceId != undone.SourceId).ToList(),
        };
    }

    public UndoPlan? PlanUndo(string changeId)
    {
        var entry = Entries.FirstOrDefault(item => item.Id == changeId);
        if (entry is null || entry.Undone)
        {
            return null;
        }

        return entry.Kind == ChangeKind.Created || entry.Before is null
            ? new UndoPlan.Delete(entry.CalendarId, entry.EventId)
            : new UndoPlan.Restore(entry.CalendarId, entry.EventId, entry.Before);
    }

    public PostChangeBook Prune(DateTimeOffset now) => this with
    {
        Entries = Entries.Where(entry => now - entry.At <= Keep).TakeLast(MaxEntries).ToList(),
        Seen = Seen.Where(pair => now - pair.Value <= Keep).ToDictionary(pair => pair.Key, pair => pair.Value),
        Pending = Pending.Where(ask => now - ask.At <= KeepAsks).ToList(),
        Notes = Notes.Where(note => note.On.AddDays(KeepNotes.Days) >= DateOnly.FromDateTime(now.DateTime)).ToList(),
    };
}

public static class PostChangeBookCodec
{
    public static string Encode(PostChangeBook book) => JsonSerializer.Serialize(book);

    /// <summary>The book, or an empty one for nothing or something unreadable. An unreadable book is not written over by a read.</summary>
    public static PostChangeBook Decode(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return PostChangeBook.Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<PostChangeBook>(stored) ?? PostChangeBook.Empty;
        }
        catch (JsonException)
        {
            return PostChangeBook.Empty;
        }
    }
}
