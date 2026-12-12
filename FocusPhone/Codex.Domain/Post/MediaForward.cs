namespace Codex.Domain.Post;

/// <summary>Where a forwarded picture or clip goes: the Messages conversation to send into, else the numbers.</summary>
public sealed record ForwardTarget(IReadOnlyList<string> Recipients, string? ConversationId);

/// <summary>A picture or clip waiting, from the viewer, for the Rolodex to say who it goes to.</summary>
public sealed record PendingForward(string SourceId, string AttachmentId, bool IsVideo);

/// <summary>
/// Forwarding from the viewer (Phase 2, release 1): who it goes to is chosen in the Rolodex, and it goes by the road a
/// reply takes, through <c>TextCascade.Media</c>: into a group's own Messages conversation, or to a person's number.
/// </summary>
public static class MediaForward
{
    public static ForwardTarget ToGroup(BridgeConversation group) =>
        new(BridgeMessageMapper.Members(group).Addresses, group.ConversationId);

    /// <summary>A person by their first number; someone with none can't be sent a picture.</summary>
    public static ForwardTarget? ToPerson(IReadOnlyList<string> phones) =>
        phones.Count == 0 ? null : new ForwardTarget([phones[0]], null);

    public static string Prompt(bool isVideo) => $"Choose who gets the {(isVideo ? "video" : "picture")}.";
}
