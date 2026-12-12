using System.Text.Json;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>What Google Messages said to one read.</summary>
public enum MessagesReadOutcome
{
    /// <summary>Marked read in Messages, which sends the read receipt if its settings say to.</summary>
    Marked,

    /// <summary>The bridge was down; nothing was asked, so nothing is counted.</summary>
    NotConnected,

    /// <summary>Messages answered and refused, or the call failed.</summary>
    Refused,
}

/// <summary>A Messages conversation read through one message (Messages' own ids, with no prefix).</summary>
public sealed record MessagesRead(string ConversationId, string MessageId, DateTimeOffset ThroughUtc);

/// <summary>One read Post owes Messages.</summary>
public sealed record OwedMessagesRead(MessagesRead Read, DateTimeOffset OwedSinceUtc, int FailedAttempts);

/// <summary>
/// The reads Post owes Google Messages (Phase 2, release 1: reading in Post, or on Dash, marks it read
/// everywhere and sends a read receipt). Reading a thread in Post marked it read in Post alone, so
/// Messages went on showing it unread and the sender never had a receipt. Now each Messages
/// conversation the thread holds is owed a read through the newest message seen (<see cref="For"/>),
/// asked of Messages at once when the bridge is up and on every connect when it is not, until it lands
/// or a week has gone (<see cref="GiveUpAfter"/>). One read a conversation: a later read replaces an
/// earlier one, and a conversation already marked through a message is not asked again.
/// Not thread-safe: the phone's store reads, changes and writes it under one lock.
/// </summary>
public sealed class MessagesReads
{
    /// <summary>How long an owed read is tried before it is let go and logged.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(7);

    /// <summary>How long a conversation's last landed read is remembered, so reopening it asks nothing.</summary>
    public static readonly TimeSpan RememberMarked = TimeSpan.FromDays(30);

    private readonly List<OwedMessagesRead> owed = [];
    private readonly Dictionary<string, DateTimeOffset> marked = new(StringComparer.Ordinal);

    public IReadOnlyList<OwedMessagesRead> Owed => owed;

    /// <summary>
    /// The reads a thread's seen messages ask for: per Messages conversation holding something incoming,
    /// its newest bridge message. Provider rows and caught notification copies have no Messages id.
    /// </summary>
    public static IReadOnlyList<MessagesRead> For(IEnumerable<TimelineItem> seen) =>
        seen.Where(item => item.Kind == TimelineItemKind.Message
                           && !string.IsNullOrEmpty(item.ExternalConversationId)
                           && MessageIdOf(item.SourceId) is not null)
            .GroupBy(item => item.ExternalConversationId!, StringComparer.Ordinal)
            .Where(conversation => conversation.Any(item => item.Incoming))
            .Select(conversation => conversation.MaxBy(item => item.TimestampUtc)!)
            .Select(newest => new MessagesRead(newest.ExternalConversationId!, MessageIdOf(newest.SourceId)!, newest.TimestampUtc))
            .ToList();

    /// <summary>
    /// Owes a read; false when Messages already has this conversation marked through it or later.
    /// A read earlier than one already owed for the conversation changes nothing.
    /// </summary>
    public bool Owe(MessagesRead read, DateTimeOffset now)
    {
        if (marked.TryGetValue(read.ConversationId, out var through) && through >= read.ThroughUtc)
        {
            return false;
        }
        var index = owed.FindIndex(entry => entry.Read.ConversationId == read.ConversationId);
        if (index < 0)
        {
            owed.Add(new OwedMessagesRead(read, now, 0));
        }
        else if (owed[index].Read.ThroughUtc < read.ThroughUtc)
        {
            owed[index] = new OwedMessagesRead(read, now, 0);
        }
        return true;
    }

    /// <summary>The reads due now, oldest first, leaving out any past <see cref="GiveUpAfter"/>.</summary>
    public IReadOnlyList<MessagesRead> Outstanding(DateTimeOffset now) =>
        owed.Where(entry => now - entry.OwedSinceUtc <= GiveUpAfter)
            .OrderBy(entry => entry.OwedSinceUtc)
            .Select(entry => entry.Read)
            .ToList();

    /// <summary>
    /// Lets go of the reads owed past <see cref="GiveUpAfter"/> (how many) and forgets landed reads
    /// older than <see cref="RememberMarked"/>.
    /// </summary>
    public int LetGo(DateTimeOffset now)
    {
        foreach (var stale in marked.Where(entry => now - entry.Value > RememberMarked).Select(entry => entry.Key).ToList())
        {
            marked.Remove(stale);
        }
        return owed.RemoveAll(entry => now - entry.OwedSinceUtc > GiveUpAfter);
    }

    /// <summary>What Messages said to one read. A later read owed meanwhile stays owed.</summary>
    public void Record(MessagesRead read, MessagesReadOutcome outcome)
    {
        var index = owed.FindIndex(entry => entry.Read == read);
        switch (outcome)
        {
            case MessagesReadOutcome.Marked:
                if (!marked.TryGetValue(read.ConversationId, out var through) || through < read.ThroughUtc)
                {
                    marked[read.ConversationId] = read.ThroughUtc;
                }
                if (index >= 0)
                {
                    owed.RemoveAt(index);
                }
                break;
            case MessagesReadOutcome.Refused when index >= 0:
                owed[index] = owed[index] with { FailedAttempts = owed[index].FailedAttempts + 1 };
                break;
        }
    }

    /// <summary>One line for a pass that did anything, counts only; null when there is nothing to say.</summary>
    public static string? Line(int landed, int refused, int waiting, int letGo)
    {
        if (landed + refused + waiting + letGo == 0)
        {
            return null;
        }
        var line = $"MESSAGES READS {landed} landed, {refused} refused, {waiting} waiting for the bridge"; // not copy: a log line
        return letGo == 0 ? line : line + $", {letGo} let go after a week"; // not copy: a log line
    }

    private static string? MessageIdOf(string sourceId)
    {
        if (!sourceId.StartsWith(BridgeMessageMapper.SourcePrefix, StringComparison.Ordinal))
        {
            return null;
        }
        var messageId = sourceId[BridgeMessageMapper.SourcePrefix.Length..];
        return messageId.Length == 0 || messageId.Contains(':') ? null : messageId;
    }

    // ---- the stored form ----

    private sealed record StoredOwed(string Conversation, string Message, long Through, long Since, int Failed);

    private sealed record StoredMarked(string Conversation, long Through);

    private sealed record Stored(List<StoredOwed>? Owed, List<StoredMarked>? Marked);

    public string Write() => JsonSerializer.Serialize(new Stored(
        owed.Select(entry => new StoredOwed(entry.Read.ConversationId, entry.Read.MessageId,
            entry.Read.ThroughUtc.ToUnixTimeMilliseconds(), entry.OwedSinceUtc.ToUnixTimeMilliseconds(), entry.FailedAttempts)).ToList(),
        marked.Select(entry => new StoredMarked(entry.Key, entry.Value.ToUnixTimeMilliseconds())).ToList()));

    /// <summary>The stored book; empty when there is none or it will not read (costing at most a read owed).</summary>
    public static MessagesReads Read(string? stored)
    {
        var book = new MessagesReads();
        if (string.IsNullOrWhiteSpace(stored))
        {
            return book;
        }
        try
        {
            var read = JsonSerializer.Deserialize<Stored>(stored);
            foreach (var entry in read?.Owed ?? [])
            {
                book.owed.Add(new OwedMessagesRead(
                    new MessagesRead(entry.Conversation, entry.Message, DateTimeOffset.FromUnixTimeMilliseconds(entry.Through)),
                    DateTimeOffset.FromUnixTimeMilliseconds(entry.Since), entry.Failed));
            }
            foreach (var entry in read?.Marked ?? [])
            {
                book.marked[entry.Conversation] = DateTimeOffset.FromUnixTimeMilliseconds(entry.Through);
            }
        }
        catch (JsonException)
        {
            return new MessagesReads();
        }
        return book;
    }
}
