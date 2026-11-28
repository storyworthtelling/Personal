using Codex.Domain.Timeline;
using Watch.Domain.Dash;

namespace Codex.Infrastructure.Dash;

/// <summary>A file, a delete or a send from the wrist.</summary>
public enum DashActKind
{
    File,
    Delete,

    /// <summary>A text from the wrist (B2): kept so a send heard twice is carried out once.</summary>
    Send,
}

/// <summary>
/// One message an act took: what Post needs to take it back (a delete is held by kind and source id) and, should the
/// phone restart inside the window, to carry it out at the source (a mail is trashed at Gmail by its message id).
/// </summary>
public sealed record ActedItem(TimelineItemKind Kind, string SourceId, string? MessageId = null)
{
    /// <summary>The message as far as holding and deleting it needs: its kind, its source id and a mail's message id.</summary>
    public TimelineItem ToItem() =>
        new(Kind, ContactKey: string.Empty, DateTimeOffset.UnixEpoch, Snippet: null, Incoming: false, SourceId) { MessageId = MessageId };
}

/// <summary>
/// An act from the wrist: what it took, and until when it can be taken back. <paramref name="Taken"/>: an undo took it
/// back. <paramref name="Done"/>: a delete was carried out at the source. <paramref name="Sent"/>: how a send went, null
/// while it is being carried out (or when the process went before it said).
/// </summary>
public sealed record DashActRecord(
    string Act, DashActKind Kind, IReadOnlyList<ActedItem> Items, DateTimeOffset Until, bool Taken = false, bool Done = false,
    DashSendOutcome? Sent = null);

/// <summary>What an undo from the wrist takes back, or why it takes nothing.</summary>
public sealed record DashUndoPlan(DashOutcome Outcome, DashActKind Kind, IReadOnlyList<ActedItem> Items);

/// <summary>
/// The acts the wrist made in the last while, by the watch's own name for each, so an undo takes back exactly what its
/// act took: a whole correspondence filed from People waiting included, whose messages the watch never listed. An undo
/// after its act's window is too late, since Post may already have carried the act out at the source. Shared between
/// the Data Layer listener's threads, so every access is locked (as <see cref="DeleteBuffer"/> is).
///
/// <para>Kept on the phone across a restart (B2, <see cref="DashActsCodec"/>): a duplicated act heard after the process
/// came back is still done once, a send heard twice is answered as it went and never sent again, and a delete still
/// inside its window when the process went is still owed (<see cref="Owed"/>) until it is carried out (<see cref="Settle"/>).</para>
/// </summary>
public sealed class DashActs
{
    /// <summary>
    /// Acts kept, newest last. Past it the oldest settled are let go (the fix round, finding 8): never a delete still owed,
    /// an act whose window is open, or a send still being carried out, however many that leaves.
    /// </summary>
    public const int Kept = 64;

    private readonly object gate = new();
    private readonly List<DashActRecord> acts = [];

    public bool Knows(string act)
    {
        lock (gate)
        {
            return acts.Any(record => record.Act == act);
        }
    }

    /// <summary>An act heard at <paramref name="now"/>; past <see cref="Kept"/>, the oldest settled are let go.</summary>
    public void Record(DashActRecord record, DateTimeOffset now)
    {
        lock (gate)
        {
            acts.RemoveAll(known => known.Act == record.Act);
            acts.Add(record);
            while (acts.Count > Kept && acts.FindIndex(known => Settled(known, now)) is var oldest and >= 0)
            {
                acts.RemoveAt(oldest);
            }
        }
    }

    /// <summary>An act read back from the book, with no moment to judge a window by: only a finished send is let go.</summary>
    public void Record(DashActRecord record) => Record(record, DateTimeOffset.MinValue);

    // Nothing more can come of it: a send that finished; a filing (or an undo kept ahead of its act) whose window closed;
    // a delete whose window closed and that was taken back or carried out at the source.
    private static bool Settled(DashActRecord record, DateTimeOffset now) => record.Kind switch
    {
        DashActKind.Send => record.Sent is not null,
        DashActKind.Delete => (record.Taken || record.Done) && now > record.Until,
        _ => now > record.Until,
    };

    /// <summary>
    /// What an undo takes back. Inside the window, the act's messages, once: an undo heard twice takes nothing the second
    /// time. After the window, nothing: the act stands, and the wrist's ring had already said so; a delete not yet carried
    /// out is still owed. A send is never undone. An undo for an act not yet heard is kept, so that act is never done.
    /// </summary>
    public DashUndoPlan Undo(string act, DateTimeOffset now)
    {
        lock (gate)
        {
            var index = acts.FindIndex(record => record.Act == act);
            if (index < 0)
            {
                // Heard before its act (two messages can cross): kept as taken back, so the act that follows is known and
                // done never (B5). It takes nothing now, and is never owed.
                Record(new DashActRecord(act, DashActKind.File, [], now + DashLimits.MaxWindow, Taken: true), now);
                return new DashUndoPlan(DashOutcome.Unknown, DashActKind.File, []);
            }
            if (acts[index].Kind == DashActKind.Send)
            {
                return new DashUndoPlan(DashOutcome.Unknown, DashActKind.File, []);
            }

            var record = acts[index];
            if (record.Taken)
            {
                return new DashUndoPlan(DashOutcome.Again, record.Kind, []);
            }
            if (now > record.Until)
            {
                return new DashUndoPlan(DashOutcome.TooLate, record.Kind, []);
            }
            acts[index] = record with { Taken = true };
            return new DashUndoPlan(DashOutcome.TakenBack, record.Kind, record.Items);
        }
    }

    /// <summary>Whether an undo took the act back, or kept it from ever being done: never a send.</summary>
    public bool IsTakenBack(string act)
    {
        lock (gate)
        {
            return acts.Any(record => record.Act == act && record.Kind != DashActKind.Send && record.Taken);
        }
    }

    /// <summary>The deletes not taken back and not yet carried out at the source, oldest first.</summary>
    public IReadOnlyList<DashActRecord> Owed()
    {
        lock (gate)
        {
            return acts.Where(record => record.Kind == DashActKind.Delete && !record.Taken && !record.Done).ToList();
        }
    }

    /// <summary>The act was carried out at the source: it is no longer owed.</summary>
    public void Settle(string act) => Change(act, record => record with { Done = true });

    /// <summary>A send from the wrist is being carried out: heard again, it is not sent again.</summary>
    public void Sending(string act, DateTimeOffset now) => Record(new DashActRecord(act, DashActKind.Send, [], now), now);

    /// <summary>How the send went.</summary>
    public void Sent(string act, DashSendOutcome outcome) => Change(act, record => record with { Sent = outcome });

    /// <summary>
    /// How a send the wrist named went, for its answer when it is heard again: <see cref="DashSendOutcome.MayHaveGone"/>
    /// while it is being carried out or when the process went before it said, since Post cannot tell whether it went and
    /// never sends it twice (the fix round: the wrist tries again under the same name). Null when no send has that name.
    /// </summary>
    public DashSendOutcome? SendAnswer(string act)
    {
        lock (gate)
        {
            return acts.FirstOrDefault(record => record.Act == act && record.Kind == DashActKind.Send) is { } send
                ? send.Sent ?? DashSendOutcome.MayHaveGone
                : null;
        }
    }

    public IReadOnlyList<DashActRecord> All
    {
        get
        {
            lock (gate)
            {
                return acts.ToList();
            }
        }
    }

    public static DashActs From(IEnumerable<DashActRecord> records)
    {
        var book = new DashActs();
        foreach (var record in records)
        {
            book.Record(record);
        }
        return book;
    }

    private void Change(string act, Func<DashActRecord, DashActRecord> change)
    {
        lock (gate)
        {
            var index = acts.FindIndex(record => record.Act == act);
            if (index >= 0)
            {
                acts[index] = change(acts[index]);
            }
        }
    }
}
