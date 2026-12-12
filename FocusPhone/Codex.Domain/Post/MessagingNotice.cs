using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>One message as a Google Messages notification lists it. A null sender is the owner.</summary>
public sealed record NoticeMessage(string? SenderName, long TimestampMs, string? Text, string? MimeType = null);

/// <summary>
/// A Google Messages notification, reduced to what Post reads from it: the conversation's
/// id (the notification's shortcut id), its title, whether Messages calls it a group, and
/// the messages it lists. The head builds this from the notification's MessagingStyle; the
/// rules for turning it into timeline items live here so they can be tested.
/// </summary>
public sealed record MessagingNotice(
    string? ConversationId,
    string? Title,
    bool IsGroup,
    IReadOnlyList<NoticeMessage> Messages);

/// <summary>
/// Turns a Google Messages notification into timeline items. While the bridge is unpaired
/// this is the only route an RCS message has into Post, and it used to key every message on
/// its sender — so a group conversation landed as a scatter of one-to-one threads, one per
/// member who spoke. A group now threads on its conversation instead.
/// </summary>
public static class MessagingNoticeMapper
{
    /// <summary>The <see cref="TimelineItem.GroupId"/> prefix for a group known only from a notification.</summary>
    public const string GroupPrefix = "rcs:";

    /// <param name="bridgeGroup">
    /// The group the bridge knows this notification to be (<see cref="KnownConversations.GroupFor"/>). Its messages then
    /// thread as that group, with every member and Messages' conversation to reply into, so a notification's copy meets
    /// the bridge's copy in one correspondence rather than a second one (Phase 2, release 1).
    /// </param>
    public static IReadOnlyList<TimelineItem> Map(
        MessagingNotice notice, Func<string, string> contactKeyFor, BridgeConversation? bridgeGroup = null)
    {
        var known = notice.IsGroup ? bridgeGroup : null;
        var groupId = known is null ? GroupIdFor(notice) : BridgeMessageMapper.GroupPrefix + known.ConversationId;
        var (members, addresses) = known is null ? ([], []) : BridgeMessageMapper.Members(known);
        var titleKey = string.IsNullOrWhiteSpace(notice.Title) ? null : contactKeyFor(notice.Title);

        var senders = notice.Messages
            .Where(message => !string.IsNullOrWhiteSpace(message.SenderName))
            .Select(message => contactKeyFor(message.SenderName!))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToList();

        var items = new List<TimelineItem>();
        foreach (var message in notice.Messages)
        {
            var fromOwner = string.IsNullOrWhiteSpace(message.SenderName);
            // The owner's own message is keyed on who it went to: the other person in a
            // one-to-one, the group itself in a group.
            var contactKey = fromOwner ? (groupId ?? titleKey) : contactKeyFor(message.SenderName!);
            if (contactKey is null)
            {
                continue;
            }

            items.Add(new TimelineItem(
                TimelineItemKind.Message,
                contactKey,
                DateTimeOffset.FromUnixTimeMilliseconds(message.TimestampMs),
                TextOrMedia(message),
                Incoming: !fromOwner,
                // The id this listener has always used, so a message already cached under it
                // is updated in place — and moved into its group — rather than doubled.
                SourceId: $"{contactKey}:{message.TimestampMs}")
            {
                GroupId = groupId,
                // Only the members who have spoken, which is why ParticipantAddresses stays
                // empty: this is not the group, and nothing may be sent to it as if it were.
                // A group the bridge knows is the whole group, so it is said in full.
                Participants = groupId is null ? [] : known is null ? senders : members,
                ParticipantAddresses = addresses,
                ExternalConversationId = known?.ConversationId,
            });
        }
        return items;
    }

    // A notification's picture or clip has a type and, often, no words; the row says what it is.
    // The notification's own content grant does not outlive it, so there is nothing to open.
    private static string? TextOrMedia(NoticeMessage message) =>
        string.IsNullOrWhiteSpace(message.Text) && !string.IsNullOrEmpty(message.MimeType)
            ? AttachmentSummary.Describe([new AttachmentRef("rcs-notice", null, message.MimeType, 0)])
            : message.Text;

    /// <summary>The conversation's own name, when it is a group — offered as a title until the owner names it.</summary>
    public static string? GroupTitle(MessagingNotice notice) =>
        notice.IsGroup && !string.IsNullOrWhiteSpace(notice.Title) ? notice.Title.Trim() : null;

    // The shortcut id is Messages' own conversation id, so it survives a rename; the title
    // is the fallback. With neither, nothing stable exists to thread on, and a key invented
    // per notification would split one group into many.
    private static string? GroupIdFor(MessagingNotice notice)
    {
        if (!notice.IsGroup)
        {
            return null;
        }
        if (!string.IsNullOrWhiteSpace(notice.ConversationId))
        {
            return GroupPrefix + notice.ConversationId;
        }
        return string.IsNullOrWhiteSpace(notice.Title) ? null : $"{GroupPrefix}title:{notice.Title.Trim()}";
    }
}

/// <summary>Whether Post knows everyone in a group, and so may send to it.</summary>
public static class GroupMembership
{
    /// <summary>
    /// True for a group read from the provider, whose address list is the whole group. A
    /// group known only from notifications lists just the members who have spoken, so a
    /// group MMS to it would leave people out without anyone noticing.
    /// </summary>
    public static bool IsKnown(string? groupId) =>
        groupId is not null && !groupId.StartsWith(MessagingNoticeMapper.GroupPrefix, StringComparison.Ordinal);
}
