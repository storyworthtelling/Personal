using System.Text.Json;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>What Google Messages said to one delete.</summary>
public enum MessagesDeleteOutcome
{
    /// <summary>Gone in Messages, and so on the phone.</summary>
    Deleted,

    /// <summary>The bridge was down; nothing was asked, so nothing is counted.</summary>
    NotConnected,

    /// <summary>Messages answered and refused, or the call failed.</summary>
    Refused,
}

/// <summary>One Messages delete Post owes. <see cref="MessageId"/> is Messages' own id, with no prefix.</summary>
/// <see cref="NotBeforeUtc"/> holds it while the act that owed it can still be undone.
public sealed record OwedMessagesDelete(string MessageId, DateTimeOffset OwedSinceUtc, int FailedAttempts)
{
    public DateTimeOffset NotBeforeUtc { get; init; } = OwedSinceUtc;
}

/// <summary>A text caught from Messages' notification that the owner filed or deleted, waiting for the bridge's copy.</summary>
public sealed record AwaitedTwin(TimelineItem Copy, DateTimeOffset GoneAtUtc);

/// <summary>
/// The deletes Post owes Google Messages (Phase 2, release 1: filing or deleting in Post deletes
/// it in Messages too). Two ways that used to fail without a sound:
/// <list type="bullet">
/// <item>A bridge message deleted or filed while the bridge was down was only hidden here, so it
/// stayed in Messages for good. Now it is owed, and tried each time the bridge connects until
/// Messages takes it or a month has gone (<see cref="GiveUpAfter"/>).</item>
/// <item>A text caught from Messages' notification has no Messages id, so nothing could be deleted,
/// and once the bridge brought its own copy the message came back into the Mailbox. Now the caught
/// copy waits (<see cref="TwinWait"/>) for the bridge's copy, which is hidden and owed when it comes
/// (<see cref="Claim"/>), matched by the merge's own rule (<see cref="NearDuplicateCollapser.Shadows"/>).</item>
/// </list>
/// Not thread-safe: the phone's store reads, changes and writes it under one lock.
/// </summary>
public sealed class MessagesDeletes
{
    /// <summary>How long an owed delete is tried before it is let go and logged.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromDays(30);

    /// <summary>How long a caught text waits for the bridge's copy.</summary>
    public static readonly TimeSpan TwinWait = TimeSpan.FromDays(7);

    private readonly List<OwedMessagesDelete> owed = [];
    private readonly List<AwaitedTwin> awaited = [];

    public IReadOnlyList<OwedMessagesDelete> Owed => owed;

    public IReadOnlyList<AwaitedTwin> Awaited => awaited;

    /// <summary>
    /// Owes the delete of a bridge message (<c>gm:&lt;id&gt;</c>). False for anything else, or an id
    /// Messages cannot be asked about (one carrying a colon). Owing twice keeps the first claim.
    /// It is not asked before <paramref name="notBefore"/>, the close of the act's undo window:
    /// a delete Messages has carried out cannot be undone.
    /// </summary>
    public bool Owe(string sourceId, DateTimeOffset now, DateTimeOffset? notBefore = null)
    {
        if (MessageIdOf(sourceId) is not { } messageId)
        {
            return false;
        }
        if (owed.All(entry => entry.MessageId != messageId))
        {
            owed.Add(new OwedMessagesDelete(messageId, now, 0) { NotBeforeUtc = notBefore ?? now });
        }
        return true;
    }

    /// <summary>
    /// Keeps a caught text (a message with no provider or Messages id) until the bridge's copy of it
    /// comes. False for anything else, which has its own way to the source or none.
    /// </summary>
    public bool Await(TimelineItem copy, DateTimeOffset now)
    {
        if (!IsCaughtText(copy))
        {
            return false;
        }
        if (awaited.All(entry => entry.Copy.SourceId != copy.SourceId))
        {
            awaited.Add(new AwaitedTwin(copy, now));
        }
        return true;
    }

    /// <summary>
    /// The bridge messages among <paramref name="arrived"/> that are a caught text the owner already
    /// filed or deleted. Each is owed, and each caught text claims one copy at most. Caught texts
    /// that waited past <see cref="TwinWait"/> are forgotten.
    /// </summary>
    public IReadOnlyList<TimelineItem> Claim(IReadOnlyList<TimelineItem> arrived, DateTimeOffset now)
    {
        awaited.RemoveAll(entry => now - entry.GoneAtUtc > TwinWait);
        var claimed = new List<TimelineItem>();
        foreach (var item in arrived)
        {
            if (MessageIdOf(item.SourceId) is null || item.Kind != TimelineItemKind.Message)
            {
                continue;
            }
            var match = awaited.FirstOrDefault(entry => NearDuplicateCollapser.Shadows(item, entry.Copy));
            if (match is null)
            {
                continue;
            }
            awaited.Remove(match);
            Owe(item.SourceId, now);
            claimed.Add(item);
        }
        return claimed;
    }

    /// <summary>
    /// The Messages ids due now, oldest first, leaving out any still held for its undo window or
    /// past <see cref="GiveUpAfter"/>.
    /// </summary>
    public IReadOnlyList<string> Outstanding(DateTimeOffset now) =>
        owed.Where(entry => now - entry.OwedSinceUtc <= GiveUpAfter && entry.NotBeforeUtc <= now)
            .OrderBy(entry => entry.OwedSinceUtc)
            .Select(entry => entry.MessageId)
            .ToList();

    /// <summary>Lets go of the deletes owed past <see cref="GiveUpAfter"/>; how many.</summary>
    public int LetGo(DateTimeOffset now) => owed.RemoveAll(entry => now - entry.OwedSinceUtc > GiveUpAfter);

    /// <summary>What Messages said to one owed delete.</summary>
    public void Record(string messageId, MessagesDeleteOutcome outcome)
    {
        var index = owed.FindIndex(entry => entry.MessageId == messageId);
        if (index < 0)
        {
            return;
        }
        switch (outcome)
        {
            case MessagesDeleteOutcome.Deleted:
                owed.RemoveAt(index);
                break;
            case MessagesDeleteOutcome.Refused:
                owed[index] = owed[index] with { FailedAttempts = owed[index].FailedAttempts + 1 };
                break;
        }
    }

    /// <summary>The owner took a filing back: whatever it owed Messages is no longer owed.</summary>
    public void Withdraw(string sourceId)
    {
        if (MessageIdOf(sourceId) is { } messageId)
        {
            owed.RemoveAll(entry => entry.MessageId == messageId);
        }
        awaited.RemoveAll(entry => entry.Copy.SourceId == sourceId);
    }

    /// <summary>One line for a pass that did anything, counts only; null when there is nothing to say.</summary>
    public static string? Line(int landed, int refused, int waiting, int letGo)
    {
        if (landed + refused + waiting + letGo == 0)
        {
            return null;
        }
        var line = $"MESSAGES DELETES {landed} landed, {refused} refused, {waiting} waiting for the bridge"; // not copy: a log line
        return letGo == 0 ? line : line + $", {letGo} let go after a month"; // not copy: a log line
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

    // A caught text's id is "<contact key>:<millis>" (MessagingNoticeMapper); every other text names its source.
    private static bool IsCaughtText(TimelineItem item) =>
        item.Kind == TimelineItemKind.Message
        && item.SourceId.Contains(':')
        && !SourcePrefixes.Any(prefix => item.SourceId.StartsWith(prefix, StringComparison.Ordinal));

    private static readonly string[] SourcePrefixes = ["sms:", "mms:", BridgeMessageMapper.SourcePrefix, "note:", "fivm:", "vm:"];

    // ---- the stored form ----

    private sealed record StoredOwed(string Id, long Since, int Failed, long? NotBefore);

    private sealed record StoredTwin(string SourceId, string ContactKey, long At, string? Snippet, bool Incoming, string? GroupId, long Gone);

    private sealed record Stored(List<StoredOwed>? Owed, List<StoredTwin>? Awaited);

    public string Write() => JsonSerializer.Serialize(new Stored(
        owed.Select(entry => new StoredOwed(entry.MessageId, entry.OwedSinceUtc.ToUnixTimeMilliseconds(), entry.FailedAttempts,
            entry.NotBeforeUtc.ToUnixTimeMilliseconds())).ToList(),
        awaited.Select(entry => new StoredTwin(entry.Copy.SourceId, entry.Copy.ContactKey,
            entry.Copy.TimestampUtc.ToUnixTimeMilliseconds(), entry.Copy.Snippet, entry.Copy.Incoming, entry.Copy.GroupId,
            entry.GoneAtUtc.ToUnixTimeMilliseconds())).ToList()));

    /// <summary>The stored book; empty when there is none or it will not read (costing at most a delete owed).</summary>
    public static MessagesDeletes Read(string? stored)
    {
        var book = new MessagesDeletes();
        if (string.IsNullOrWhiteSpace(stored))
        {
            return book;
        }
        try
        {
            var read = JsonSerializer.Deserialize<Stored>(stored);
            foreach (var entry in read?.Owed ?? [])
            {
                var since = DateTimeOffset.FromUnixTimeMilliseconds(entry.Since);
                book.owed.Add(new OwedMessagesDelete(entry.Id, since, entry.Failed)
                {
                    NotBeforeUtc = entry.NotBefore is { } notBefore ? DateTimeOffset.FromUnixTimeMilliseconds(notBefore) : since,
                });
            }
            foreach (var entry in read?.Awaited ?? [])
            {
                var copy = new TimelineItem(TimelineItemKind.Message, entry.ContactKey,
                    DateTimeOffset.FromUnixTimeMilliseconds(entry.At), entry.Snippet, entry.Incoming, entry.SourceId)
                {
                    GroupId = entry.GroupId,
                };
                book.awaited.Add(new AwaitedTwin(copy, DateTimeOffset.FromUnixTimeMilliseconds(entry.Gone)));
            }
        }
        catch (JsonException)
        {
            return new MessagesDeletes();
        }
        return book;
    }
}
