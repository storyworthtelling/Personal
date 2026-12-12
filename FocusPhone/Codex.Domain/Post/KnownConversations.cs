using System.Text.Json;
using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>
/// The Google Messages conversations Post has heard of from the bridge, kept on the phone so they outlive the process
/// (Phase 2, release 1). The bridge says who is in a conversation, and whether it is a group, only when it lists it; a
/// message heard before that was threaded as nobody's group, so after every restart a group could land as two
/// correspondences (and filing one left the other). Kept here, a message is mapped with its conversation from the
/// first moment, a notification's copy of a group text threads with the bridge's copy, a group carries the name
/// Messages gives it, and the Rolodex can list the groups.
/// </summary>
public sealed class KnownConversations
{
    /// <summary>How many are kept: the most recently active.</summary>
    public const int Keep = 300;

    public static readonly KnownConversations Empty = new(new Dictionary<string, BridgeConversation>(StringComparer.Ordinal));

    private readonly Dictionary<string, BridgeConversation> byId;

    private KnownConversations(Dictionary<string, BridgeConversation> byId)
    {
        this.byId = byId;
    }

    /// <summary>The groups, the most recently active first.</summary>
    public IReadOnlyList<BridgeConversation> Groups =>
        byId.Values.Where(BridgeMessageMapper.IsGroup).OrderByDescending(c => c.LastTimestamp).ToList();

    public BridgeConversation? Find(string conversationId) => byId.GetValueOrDefault(conversationId);

    /// <summary>Keeps what the bridge said about a conversation. The same instance when nothing changed, so a caller can skip a write.</summary>
    public KnownConversations Remember(BridgeConversation conversation)
    {
        if (byId.TryGetValue(conversation.ConversationId, out var known) && Same(known, conversation))
        {
            return this;
        }
        var copy = new Dictionary<string, BridgeConversation>(byId, StringComparer.Ordinal)
        {
            [conversation.ConversationId] = conversation,
        };
        return new KnownConversations(copy);
    }

    /// <summary>
    /// The known group a Messages notification belongs to: the one with its shortcut id (Messages' own conversation
    /// id), else the only known group with its title. Two groups can share a name, so a shared name finds neither.
    /// </summary>
    public BridgeConversation? GroupFor(string? noticeConversationId, string? title)
    {
        if (noticeConversationId is not null && Find(noticeConversationId) is { } byShortcut)
        {
            return BridgeMessageMapper.IsGroup(byShortcut) ? byShortcut : null;
        }
        var name = title?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }
        var named = Groups.Where(group => NameOf(group) == name).Take(2).ToList();
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>The known group a correspondence's thread key names, or null for a person or a group the bridge did not bring.</summary>
    public BridgeConversation? ForThreadKey(string threadKey)
    {
        var prefix = TimelineMerger.GroupThreadKey(BridgeMessageMapper.GroupPrefix);
        if (!threadKey.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var conversation = Find(threadKey[prefix.Length..]);
        return conversation is not null && BridgeMessageMapper.IsGroup(conversation) ? conversation : null;
    }

    /// <summary>A group's own name in Messages, or null for a person or a group with none.</summary>
    public static string? NameOf(BridgeConversation conversation) =>
        BridgeMessageMapper.IsGroup(conversation) && !string.IsNullOrWhiteSpace(conversation.Name) ? conversation.Name.Trim() : null;

    /// <summary>A group as a correspondence with nothing in it yet: its key, its members and where its replies go.</summary>
    public static ContactThread ThreadFor(BridgeConversation group)
    {
        var (keys, addresses) = BridgeMessageMapper.Members(group);
        return new ContactThread(
            TimelineMerger.GroupThreadKey(BridgeMessageMapper.GroupPrefix + group.ConversationId),
            [],
            BridgeTimestamp.ToInstant(group.LastTimestamp))
        {
            IsGroup = true,
            Participants = keys,
            ParticipantAddresses = addresses,
        };
    }

    public string Write() => JsonSerializer.Serialize(byId.Values
        .OrderByDescending(c => c.LastTimestamp)
        .Take(Keep)
        .Select(c => new Stored(
            c.ConversationId, c.Name, c.IsGroup, c.LastTimestamp,
            c.Participants.Select(p => new StoredParticipant(p.Id, p.Number, p.Name, p.IsMe)).ToList()))
        .ToList());

    /// <summary>The book as written; anything unreadable reads as empty, since the bridge lists every conversation again.</summary>
    public static KnownConversations Read(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return Empty;
        }
        try
        {
            var read = JsonSerializer.Deserialize<List<Stored>>(stored) ?? [];
            var byId = new Dictionary<string, BridgeConversation>(StringComparer.Ordinal);
            foreach (var entry in read.Where(entry => !string.IsNullOrEmpty(entry.Id)))
            {
                byId[entry.Id] = new BridgeConversation(
                    entry.Id,
                    entry.Name ?? string.Empty,
                    entry.Group,
                    (entry.People ?? []).Select(p => new BridgeParticipant(p.Id ?? string.Empty, p.Number ?? string.Empty, p.Name ?? string.Empty, p.Me)).ToList())
                {
                    LastTimestamp = entry.At,
                };
            }
            return new KnownConversations(byId);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static bool Same(BridgeConversation a, BridgeConversation b) =>
        a.Name == b.Name
        && a.IsGroup == b.IsGroup
        && a.LastTimestamp == b.LastTimestamp
        && a.Participants.SequenceEqual(b.Participants);

    private sealed record Stored(string Id, string? Name, bool Group, long At, List<StoredParticipant>? People);

    private sealed record StoredParticipant(string? Id, string? Number, string? Name, bool Me);
}
